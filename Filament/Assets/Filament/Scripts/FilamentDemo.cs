using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Filament
{
    [DisallowMultipleComponent]
    public sealed partial class FilamentDemo : MonoBehaviour
    {
        public enum Colour { Noir, Merlot, Brume, Perle }
        public enum Weave { Plain, Diamond, Strain }
        [Range(10,100)] public float denier = 34;
        [Range(0,1)] public float gloss = .68f;
        [Range(0,1)] public float returnSpeed = .65f;
        public Colour dye;
        public Weave weave;
        public bool idle = true, allowRuns;
        public enum Stance { SidePoint, DemiPointe, Together }
        public Stance pose;
        int lastStyle=-1;
#if !UNITY_WEBGL || UNITY_EDITOR
        bool poseOpen;
#endif
        static readonly int[] PoseKeys={3,5,7};
        static readonly string[] Names={"Side point","Demi-pointe","Together"};
        static readonly float[] Angles={1.88f,2.04f,1.615f};
        static readonly float[] Framing={.924f,.951f,.893f};
        static readonly float[] FootScale={.407f,.410f,.343f};
        static readonly float[] Widths={.660f,.475f,.368f};
        static readonly Vector3[] Centers={
            new Vector3(.034f,.369f,0),new Vector3(0,.397f,0),new Vector3(0,.372f,0)};
        static readonly Vector3[] Feet={
            new Vector3(.061f,.102f,.058f),new Vector3(0,.126f,.065f),new Vector3(0,.092f,.068f)};
        void ChangePose(int index){
#if !UNITY_WEBGL || UNITY_EDITOR
            poseOpen=false;
#endif
            if(index==lastStyle)return;
            pose=(Stance)index;lastStyle=index;
            foreach(var l in legs)l.fabric.Style=index;
            Reframe(false);
            UpdateMaterials();
        }
        static readonly Vector4[] Dyes = {
            new Vector4(.063f,.049f,.079f,1),new Vector4(.354f,.058f,.142f,1),
            new Vector4(.134f,.222f,.341f,1),new Vector4(.714f,.685f,.661f,1)
        };
        static readonly Color[] Swatches = {
            new Color(.151f,.122f,.169f),new Color(.43f,.127f,.245f),
            new Color(.294f,.364f,.46f),new Color(.984f,.947f,.896f)
        };
        sealed class Leg {
            public Membrane fabric;
            public Mesh skin,shell;
            public Material back,front,baseLayer;
            public Vector4[] rows=new Vector4[12];
            public Vector3[] points,normals;
            public Vector2[] lift,strain;
            public int[] sample,contact;
            public float time;
            public Vector4 damage;
            public void Upload(){
                fabric.SetRun(damage.x,damage.y,damage.z);
                for(int i=0;i<sample.Length;i++){
                    int j=sample[i];
                    points[i]=At(fabric.Pos,j);normals[i]=At(fabric.Normal,j);
                    strain[i].x=fabric.Strain[j];
                }
                for(int i=0;i<lift.Length;i++)lift[i].x=fabric.Lift[contact[i]];
                shell.vertices=points;shell.normals=normals;shell.uv2=strain;skin.uv2=lift;
                shell.bounds=region;
            }
        }
        static readonly Bounds region=new Bounds(new Vector3(0,.4f,0),new Vector3(1.7f,1.9f,1.6f));
        readonly List<Object> owned = new List<Object>();
        readonly List<Material> layers = new List<Material>();
        readonly Leg[] legs=new Leg[2];
        Leg held,pinned;
        Shader silk;
        Material background;
        Camera lens;
        Vector3 pivot,aim,view,right,up,grabPlane,panFrom;
        Vector2 startPointer;
        float yaw,pitch,span,baseYaw,basePitch,clock,stance=.65f;
        bool closeUp,orbit,pan,armed,clean;
        int lastW,lastH;
        static Vector3 Mirror(Vector3 v)=>new Vector3(v.x,v.y,-v.z);
        static Vector3 At(float[] a,int i)=>new Vector3(a[i*3],a[i*3+1],a[i*3+2]);
        static Vector3 ReadV(BinaryReader b)=>new Vector3(b.ReadSingle(),b.ReadSingle(),b.ReadSingle());
        T Keep<T>(T o) where T : Object { owned.Add(o); return o; }
        GameObject Child(string title,Transform parent) {
            var go=new GameObject(title);go.transform.SetParent(parent,false);return go;
        }
        void AddLayer(string title,Transform parent,Mesh mesh,Material mat) {
            var obj=Child(title,parent);obj.AddComponent<MeshFilter>().sharedMesh=mesh;
            var mr=obj.AddComponent<MeshRenderer>();mr.sharedMaterial=mat;
            mr.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;mr.receiveShadows=false;
        }
        Material Surface(string title,Mesh mesh,int kind,int side,bool back=false) {
            var m=Keep(new Material(silk){name=title});
            m.SetFloat("_Kind",kind);m.SetFloat("_Leg",side);
            m.SetFloat("_CullMode",kind==2?0:back?1:2);
            m.SetFloat("_Side",back?-1:1);m.SetFloat("_WriteDepth",kind==0?0:1);
            m.renderQueue=kind>0?2000:back?3000:3001;
            AddLayer(title,transform,mesh,m);layers.Add(m);return m;
        }
        // Data is right-handed, +Z is towards the toes. The GPU reflects Z once.
        // The mirrored leg therefore uses the original triangle winding.
        void Indices(Mesh mesh,int[] index,int side){
            if(side>0)for(int i=0;i<index.Length;i+=3){
                int t=index[i+1];index[i+1]=index[i+2];index[i+2]=t;
            }
            mesh.triangles=index;mesh.bounds=region;
        }
        Mesh ReadMesh(BinaryReader b,Leg leg,int side){
            int n=b.ReadInt32(),count=b.ReadInt32();
            var m=Keep(new Mesh{name=leg==null?"Pleats":"Skin"});
            if(n>65535)m.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
            var v=new Vector3[n];var normal=new Vector3[n];var uv=new Vector2[n];var index=new int[count];
            if(leg!=null){m.MarkDynamic();leg.contact=new int[n];leg.lift=new Vector2[n];}
            for(int i=0;i<n;i++){
                v[i]=ReadV(b);normal[i]=ReadV(b);uv[i]=new Vector2(b.ReadSingle(),b.ReadSingle());
                if(leg!=null)leg.contact[i]=(int)uv[i].y;
            }
            for(int i=0;i<count;i++)index[i]=b.ReadInt32();
            m.vertices=v;m.normals=normal;m.uv=uv;m.uv2=new Vector2[n];
            m.SetUVs(2,new List<Vector3>(v));Indices(m,index,side);return m;
        }
        Leg CreateLeg(byte[] data,BinaryReader b,int side) {
            var f=new Membrane(data,side);
            var leg=new Leg{fabric=f};
            b.BaseStream.Position=0;leg.skin=ReadMesh(b,leg,side);
            leg.baseLayer=Surface("Skin "+side,leg.skin,1,side);
            int n=f.N, rows=f.Rings, size=(n+1)*rows;
            var mesh=leg.shell=Keep(new Mesh{name="Knit "+side});mesh.MarkDynamic();
            leg.points=new Vector3[size];leg.normals=new Vector3[size];leg.strain=new Vector2[size];
            leg.sample=new int[size];var rest=new List<Vector3>(size);
            var uv=new Vector2[size];var tris=new int[(rows-1)*n*6];
            int k=0;
            for(int i=0;i<rows;i++)for(int j=0;j<=n;j++){
                int a=i*(n+1)+j,src=i*n+j%n;
                leg.sample[a]=src;rest.Add(At(f.Form,src));
                uv[a]=new Vector2((float)j/n,f.Length[i]);
                if(i==rows-1||j==n)continue;
                tris[k++]=a;tris[k++]=a+1;tris[k++]=a+n+1;
                tris[k++]=a+1;tris[k++]=a+n+2;tris[k++]=a+n+1;
            }
            leg.Upload();mesh.uv=uv;mesh.SetUVs(2,rest);Indices(mesh,tris,side);
            leg.back=Surface("Knit inside "+side,mesh,0,side,true);
            leg.front=Surface("Knit outside "+side,mesh,0,side);return leg;
        }
        void Start(){
            Application.targetFrameRate=60;
#if UNITY_WEBGL && !UNITY_EDITOR
            WebGLInput.captureAllKeyboardInput=false;
#endif
            var form=Resources.Load<TextAsset>("Form");
            var body=Resources.Load<TextAsset>("Atelier");
            silk=Resources.Load<Shader>("Filament");
            var backdrop=Resources.Load<Shader>("Backdrop");
            if(!form||!body||!silk||!backdrop||!silk.isSupported||!backdrop.isSupported){
                Debug.LogError("Filament requires both meshes and supported studio shaders in Resources.");enabled=false;return;
            }
            lens=Child("Studio camera",transform).AddComponent<Camera>();
            lens.tag="MainCamera";lens.orthographic=true;lens.nearClipPlane=.02f;lens.farClipPlane=5;
            lens.clearFlags=CameraClearFlags.SolidColor;lens.backgroundColor=Color.black;lens.allowHDR=false;
            var urp=lens.GetUniversalAdditionalCameraData();
            urp.renderPostProcessing=false;
            urp.renderShadows=false;
            urp.requiresDepthTexture=false;
            urp.requiresColorTexture=false;
            var bg=Keep(new Mesh{name="Backdrop quad"});
            bg.vertices=new[]{new Vector3(-1,-1,0),new Vector3(1,-1,0),new Vector3(1,1,0),new Vector3(-1,1,0)};
            bg.triangles=new[]{0,2,1,0,3,2};
            background=Keep(new Material(backdrop));background.renderQueue=1000;
            AddLayer("Studio floor",lens.transform,bg,background);
            using(var b=new BinaryReader(new MemoryStream(body.bytes))){
                var bytes=form.bytes; legs[0]=CreateLeg(bytes,b,1);legs[1]=CreateLeg(bytes,b,-1);
                Surface("Pleated skirt",ReadMesh(b,null,0),2,0);
            }
            ChangePose((int)pose);
            Report(true);
        }
        void Reframe(bool foot,bool repair=false) {
            held=pinned=null;hover=orbit=pan=armed=false;closeUp=foot;
            foreach(var l in legs){l.fabric.Reset();l.time=0;if(repair)l.damage=Vector4.zero;l.Upload();}
            int k=(int)pose;
            yaw=foot?1.845f:Angles[k];pitch=foot?.444f:.157f;
            pivot=foot?Feet[k]:Centers[k];
            span=Mathf.Max(foot?FootScale[k]:Framing[k],Widths[k]/lens.aspect);
            PositionCamera();
        }
        void PositionCamera() {
            lastW=Screen.width;lastH=Screen.height;
            float c=Mathf.Cos(yaw),s=Mathf.Sin(yaw),h=Mathf.Cos(pitch),q=Mathf.Sin(pitch);
            view=new Vector3(c*h,q,s*h);right=new Vector3(s,0,-c);up=new Vector3(-c*q,h,-s*q);
            aim=clean||compact?pivot:pivot-right*(span*Mathf.Min(.085f,lens.aspect*.052f));
            lens.orthographicSize=span*.5f;
            lens.transform.SetPositionAndRotation(Mirror(aim+view*1.25f),Quaternion.LookRotation(-Mirror(view),Mirror(up)));
            Transform paper=lens.transform.GetChild(0);
            paper.localPosition=Vector3.forward*3.15f;paper.localScale=new Vector3(span*.5f*lens.aspect,span*.5f,1);
            background.SetVector("_Pivot",aim);background.SetVector("_AxisR",right*span*lens.aspect*.5f);
            background.SetVector("_AxisU",up*span*.5f);background.SetVector("_Lens",view);
            foreach(var m in layers)m.SetVector("_Lens",view);
            foreach(var l in legs){
                int k=(int)pose;
                float depth=k==0?-.071f:k==1?.047f:0;
                bool near=l.fabric.Side*(view.x*.15f+view.z*depth)>0;
                l.back.renderQueue=near?3002:3000;l.front.renderQueue=l.back.renderQueue+1;
            }
        }
        void UpdateMaterials() {
            var h=legs[0].fabric;
            h.Pose(stance);
            var hem=new Vector4(h.Rig[52],h.Rig[53],h.Rig[54],h.Rig[55]);
            background.SetFloat("_Stance",stance);
            foreach(var m in layers){
                m.SetVector("_Dye",Dyes[(int)dye]);m.SetFloat("_Den",denier);m.SetFloat("_Gloss",gloss);
                m.SetFloat("_Mode",(float)weave);m.SetFloat("_Stance",stance);m.SetVector("_Hem",hem);
            }
            foreach(var l in legs){
                l.fabric.Pose(stance);
                var a=l.fabric.Rig;
                background.SetVector(l.fabric.Side<0?"_FootL":"_FootR",new Vector4(a[48],a[49],a[50],a[51]));
                for(int j=0;j<12;j++){
                    int k=4*j;l.rows[j]=new Vector4(a[k],a[k+1],a[k+2],a[k+3]);
                }
                l.baseLayer.SetVectorArray("_Rig",l.rows);l.back.SetVectorArray("_Rig",l.rows);l.front.SetVectorArray("_Rig",l.rows);
                var run=l.damage;run.w=l.fabric.Slope;l.back.SetVector("_Wound",run);l.front.SetVector("_Wound",run);
            }
        }
        void Update(){
            if(lastStyle!=(int)pose)ChangePose((int)pose);
            if(lastW!=Screen.width||lastH!=Screen.height){
                if(!playing){
                    float oldSpan=DefaultSpan((float)lastW/Mathf.Max(1,lastH));
                    span*=DefaultSpan(lens.aspect)/oldSpan;
                }
                PositionCamera();
            }
            float dt=Mathf.Min(.06f,Time.unscaledDeltaTime);
            if(playing){AdvanceDemo(dt);UpdateMaterials();Report();return;}
            if(held==null&&pinned==null&&!pan&&!orbit) {
                clock+=dt;
                float target=idle?.52f+.345f*Mathf.Sin(clock*1.26f)+.094f*Mathf.Sin(clock*2.52f+.38f)+.038f*Mathf.Cos(clock*4.14f):stance;
                stance=Mathf.Lerp(stance,target,dt*4.5f);
            }
            Simulate(dt);
            UpdateMaterials();
            Report();
        }
        float DefaultSpan(float ratio){
            int k=(int)pose;
            return Mathf.Max(closeUp?FootScale[k]:Framing[k],Widths[k]/Mathf.Max(.05f,ratio));
        }
        void Simulate(float dt){
            foreach(var l in legs){
                if(!allowRuns&&l.damage.z>0){l.time=0;l.damage=Vector4.zero;l.Upload();}
                var f=l.fabric;
                if(!f.Moving)continue;
                f.Step(dt,returnSpeed);
                if(allowRuns&&f.Held&&f.Extension>.108f){
                    l.time+=dt;
                    if(l.time>.29f){
                        if(l.damage.z<.01f)l.damage=new Vector4(f.CenterU,f.CenterV,.015f,0);
                        if(Mathf.Abs(l.damage.y-f.CenterV)<.094f&&Mathf.Abs(Mathf.Repeat(l.damage.x-f.CenterU+.5f,1)-.5f)<.17f){
                            l.damage.z=Mathf.Min(1.6f,l.damage.z+dt*(l.damage.z<.29f?1.08f:1.76f));
                            if(l.damage.z>.91f&&l.damage.w==0){
                                l.damage.w=1;f.Release();if(l==held)held=null;if(l==pinned)pinned=null;armed=false;
                            }
                        }
                    }
                }else l.time=0;
                l.Upload();
            }
        }
        Vector3 Plane(Vector2 p)=>aim+(right*(p.x-Screen.width*.5f)+up*(Screen.height*.5f-p.y))*(span/Screen.height);
        void Latch(){
            if(pinned!=null){
                pinned.fabric.Release();if(held==pinned)held=null;pinned=null;armed=false;
            }else if(held!=null){pinned=held;armed=false;}
            else armed=!armed;
        }
        void Drop(){
            if(held!=null&&armed&&pinned==null)Latch();
            if(held!=null&&held!=pinned)held.fabric.Release();
            held=null;orbit=pan=false;
        }
        Leg PickAt(Vector2 p){
            Vector3 o=Plane(p)+view*1.25f,d=-view;
            float nearest=float.PositiveInfinity;
            Leg picked=null;
            foreach(var l in legs){
                if(l==pinned||l==held)continue;
                var f=l.fabric;
                if(f.Pick(o.x,o.y,o.z,d.x,d.y,d.z,stance)&&f.Hit<nearest){nearest=f.Hit;picked=l;}
            }
            return picked;
        }
        void BeginPointer(Vector2 p,int button){
            if(held!=null)return;
            if(button==0){
                if(pinned!=null){Latch();return;}
                held=PickAt(p);
            }
            if(held!=null){grabPlane=Plane(p);held.fabric.Grab();}
            else{
                pan=button==2;orbit=!pan;panFrom=pivot;
                startPointer=p;baseYaw=yaw;basePitch=pitch;
            }
        }
        void MovePointer(Vector2 p){
            if(held!=null){
                Vector3 q=Plane(p)-grabPlane;held.fabric.Pull(q.x,q.y,q.z);
            }else if(orbit||pan){
                Vector2 a=(p-startPointer)*pointerScale;
                if(pan)pivot=panFrom+(-right*(p.x-startPointer.x)+up*(p.y-startPointer.y))*(span/Screen.height);
                else{yaw=baseYaw-a.x*.009f;pitch=Mathf.Clamp(basePitch+a.y*.006f,.092f,.86f);}
                PositionCamera();
            }else hover=PickAt(p)!=null;
        }
        void Zoom(Vector2 p,float factor){
            if(held!=null)return;
            Vector3 anchor=Plane(p);
            span=Mathf.Clamp(span*factor,.105f,Mathf.Max(1.05f,Widths[(int)pose]/lens.aspect));
            PositionCamera();pivot+=anchor-Plane(p);PositionCamera();
        }
#if !UNITY_WEBGL || UNITY_EDITOR
        void Handle(Event e,bool ui) {
            Vector2 p=e.mousePosition;
            if(playing){
                if(e.type==EventType.MouseDown||e.type==EventType.KeyDown){EndDemo();e.Use();}
                return;
            }
            if(e.type==EventType.KeyDown) {
                int index=System.Array.IndexOf(PoseKeys,(int)e.keyCode-(int)KeyCode.Alpha0);
                if(index>=0&&index<Names.Length){ChangePose(index);e.Use();}
                else if(e.keyCode==KeyCode.P){idle=!idle;e.Use();}
                else if(e.keyCode==KeyCode.D){BeginDemo();e.Use();}
                else if(poseOpen&&e.keyCode==KeyCode.Escape){poseOpen=false;e.Use();}
                else if(e.keyCode==KeyCode.H||(clean&&e.keyCode==KeyCode.Escape)){clean=!clean;PositionCamera();e.Use();}
                else if(e.keyCode==KeyCode.R||e.keyCode==KeyCode.Escape){Reframe(false,true);e.Use();}
                else if(e.keyCode==KeyCode.F){Reframe(!closeUp);e.Use();}
                else if(e.keyCode==KeyCode.Space){Latch();e.Use();}
            }else if(e.type==EventType.MouseDown&&!ui&&held==null){
                BeginPointer(p,e.shift||e.button==2?2:e.alt||e.button==1?1:0);e.Use();
            }else if(e.type==EventType.MouseDrag&&(held!=null||orbit||pan)){
                MovePointer(p);e.Use();
            }else if(e.rawType==EventType.MouseUp)Drop();
            else if(e.type==EventType.ScrollWheel&&!ui&&held==null){
                Zoom(p,Mathf.Exp(Mathf.Clamp(e.delta.y*.035f,-.33f,.33f)));e.Use();
            }
        }
#endif
        void OnApplicationFocus(bool focus){if(!focus && held!=null)Drop();if(!focus)pan=orbit=false;}
#if !UNITY_WEBGL || UNITY_EDITOR
        readonly Color ink=new Color(.97f,.93f,.87f),wine=new Color(.96f,.72f,.48f),dark=new Color(.12f,.11f,.15f,.92f);
        GUIStyle label,small,wordmark,button;
        void Fill(Rect r,Color c){
            Color old=GUI.color;GUI.color=c;GUI.DrawTexture(r,Texture2D.whiteTexture);GUI.color=old;
        }
        bool Chip(Rect r,string text,bool current=false){
            Fill(r,current?ink:dark);
            button.normal.textColor=current?dark:ink;
            return GUI.Button(r,text,button);
        }
        void OnGUI() {
            if(!lens||!enabled)return;
            if(label==null){
                label=new GUIStyle(GUI.skin.label){fontSize=16};label.normal.textColor=ink;
                small=new GUIStyle(label){fontSize=13};wordmark=new GUIStyle(label){fontStyle=FontStyle.Italic,fontSize=32};
                button=new GUIStyle(label){fontSize=13,alignment=TextAnchor.MiddleCenter};
                button.hover.textColor=wine;button.active.textColor=wine;
            }
            float sc=Mathf.Clamp(Mathf.Min(Screen.height/680f,Screen.width/1000f),.35f,1.6f);
            float w=Screen.width/sc,h=Screen.height/sc,x=35,y=h*.5f-187;
            var panel=new Rect(x-8,y-8,213,397);
            var tools=new Rect(w-475,24,450,46);
            var pop=new Rect(w-467,68,304,56);
            var e=Event.current;
            bool inMenu=poseOpen&&pop.Contains(e.mousePosition/sc);
            bool inTools=tools.Contains(e.mousePosition/sc);
            if(e.type==EventType.MouseDown&&!inTools&&!inMenu)poseOpen=false;
            Handle(e,!clean&&(panel.Contains(e.mousePosition/sc)||inTools||inMenu));
            if(clean||playing)return;
            var old=GUI.matrix;GUI.matrix=Matrix4x4.Scale(new Vector3(sc,sc,1));
            GUI.Label(new Rect(x,17,270,59),"Filament",wordmark);
            if(Chip(new Rect(w-465,30,141,34),PoseKeys[(int)pose]+"    "+Names[(int)pose],poseOpen))poseOpen=!poseOpen;
            if(Chip(new Rect(w-317,30,72,34),idle?"Live  P":"Still  P",idle))idle=!idle;
            if(poseOpen){
                Fill(pop,dark);
                for(int j=0;j<Names.Length;j++)
                    if(Chip(new Rect(w-461+99*j,78,95,36),PoseKeys[j]+"  "+Names[j],j==(int)pose))ChangePose(j);
            }
            if(Chip(new Rect(w-238,30,116,34),closeUp?"Full view   F":"Detail   F"))Reframe(!closeUp);
            if(Chip(new Rect(w-114,30,83,34),"Reset   R"))Reframe(false,true);
            GUI.Label(new Rect(x,y,210,28),"FABRIC    /    "+dye,label);
            for(int i=0;i<4;i++){
                Rect r=new Rect(x+i*51,y+39,38,35);
                if((int)dye==i)Fill(new Rect(r.x-2,r.y-2,r.width+4,r.height+4),wine);
                Fill(r,dark);Fill(new Rect(r.x+2,r.y+2,r.width-4,r.height-4),Swatches[i]);
                if(GUI.Button(r,"",GUIStyle.none))dye=(Colour)i;
            }
            GUI.Label(new Rect(x,y+94,212,28),"Density                "+Mathf.RoundToInt(denier)+" D",small);
            denier=GUI.HorizontalSlider(new Rect(x,y+124,192,18),denier,10,100);
            GUI.Label(new Rect(x,y+155,212,28),"Lustre                  "+Mathf.RoundToInt(gloss*100)+" %",small);
            gloss=GUI.HorizontalSlider(new Rect(x,y+185,192,18),gloss,0,1);
            GUI.Label(new Rect(x,y+214,212,28),"Return                 "+Mathf.RoundToInt(returnSpeed*100)+" %",small);
            returnSpeed=GUI.HorizontalSlider(new Rect(x,y+244,192,18),returnSpeed,0,1);
            for(int i=0;i<3;i++)
                if(Chip(new Rect(x+66*i,y+284,62,33),((Weave)i).ToString(),i==(int)weave))weave=(Weave)i;
            if(Chip(new Rect(x,y+330,66,34),"Tear",allowRuns))allowRuns=!allowRuns;
            if(Chip(new Rect(x+71,y+330,123,34),pinned!=null?"Release":armed?"Pin on release":"Pin grab",armed||pinned!=null))Latch();
            GUI.Label(new Rect(x,h-54,655,31),"Drag fabric to stretch     /     Right drag to orbit     /     Scroll to zoom     /     Space to pin",small);
            float extension=Mathf.Max(legs[0].fabric.Extension,legs[1].fabric.Extension);
            GUI.Label(new Rect(w-133,h-71,120,42),(100*extension).ToString("0.0")+" cm",label);
            Fill(new Rect(w-131,h-34,95,2),dark);Fill(new Rect(w-131,h-34,Mathf.Min(95,450*extension),2),wine);
            GUI.matrix=old;
        }
#endif
        void OnDestroy(){foreach(var item in owned)if(item)Destroy(item);}
    }
}
