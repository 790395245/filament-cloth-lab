using UnityEngine;
namespace Filament {
    public sealed partial class FilamentDemo {
        struct Bookmark {
            public Stance pose;
            public Colour colour;
            public Weave weave;
            public bool clean,foot,runs;
            public float yaw,pitch,span,density,phase;
            public Vector3 pivot;
            public Membrane.Run[] rightDamage,leftDamage;
        }
        Bookmark restore;
        bool playing;
        int demoFrame;
        float playTime;
        void BeginDemo(){
            if(playing||held!=null||orbit||pan)return;
            restore=new Bookmark{pose=pose,colour=dye,weave=weave,clean=clean,foot=closeUp,runs=allowRuns,
                yaw=yaw,pitch=pitch,span=span,density=denier,phase=stance,pivot=pivot,
                rightDamage=legs[0].fabric.SaveRuns(),leftDamage=legs[1].fabric.SaveRuns()};
#if !UNITY_WEBGL || UNITY_EDITOR
            poseOpen=false;
#endif
            playing=clean=true;demoFrame=0;playTime=0;hover=false;
            Reframe(false,true);
        }
        void EndDemo(){
            if(!playing)return;
            playing=false;clean=restore.clean;allowRuns=restore.runs;
            pose=restore.pose;lastStyle=(int)pose;dye=restore.colour;weave=restore.weave;
            yaw=restore.yaw;pitch=restore.pitch;span=restore.span;pivot=restore.pivot;closeUp=restore.foot;
            denier=restore.density;stance=restore.phase;held=pinned=null;
            foreach(var l in legs){
                l.fabric.Style=lastStyle;
                l.fabric.RestoreRuns(l.fabric.Side>0?restore.rightDamage:restore.leftDamage);
                l.fabric.Reset();l.Upload();
            }
            PositionCamera();UpdateMaterials();Report(true);
        }
        static float Ease(float t){t=Mathf.Clamp01(t);return t*t*(3-2*t);}
        void AdvanceDemo(float dt){
            playTime+=dt*30;
            while(demoFrame<=playTime){
                if(demoFrame>=455+56*PoseKeys.Length){EndDemo();return;}
                Shot(demoFrame++);
            }
        }
        void Cut(int style){
            pose=(Stance)style;lastStyle=style;
            foreach(var l in legs)l.fabric.Style=style;
            Reframe(false,true);
        }
        void Shot(int frame){
            if(frame>=455){
                int n=(frame-455)/56,jj=(frame-455)%56;
                float t=jj/56f;
                if(jj==0)Cut(n);
                stance=.52f+.36f*Mathf.Sin(4.8f*t-.92f)+.035f*Mathf.Cos(9*t);
                dye=Colour.Noir;weave=Weave.Plain;denier=34;
                pitch=.157f;yaw=Angles[n]+.22f*(Ease(t)-.5f);
                pivot=Centers[n];span=Mathf.Max(Framing[n]+.02f,Widths[n]/lens.aspect);
                PositionCamera();return;
            }
            int start=frame<124?0:frame<223?124:frame<320?223:320;
            int j=frame-start;
            float k=(float)j/(start==0?124:start==124?99:start==223?97:135);
            if(j==0)Cut(start==0?0:start==223?2:1);
            allowRuns=start==320;
            Vector3 target,move;int grab,release;float width;
            if(start==0){
                denier=37;dye=Colour.Noir;weave=Weave.Plain;
                stance=.43f+.31f*Mathf.Sin(Mathf.Min(j,20)*.057f)+.09f*Mathf.Sin(Mathf.Max(0,j-92)*.06f);
                yaw=2.02f-.28f*Ease(k);pitch=.192f-.035f*Ease(k);span=.973f-.038f*Ease(k);width=.785f;
                pivot=new Vector3(.048f+.033f*Ease(k),.383f,.015f);
                target=new Vector3(.166f,.348f,.021f);move=new Vector3(.158f,.019f,-.029f);grab=21;release=88;
            }else if(start==124){
                denier=32;dye=Colour.Perle;weave=Weave.Plain;
                stance=.48f+.29f*Mathf.Cos(j*.051f);
                yaw=2.09f-.41f*Ease(k);pitch=.262f;span=.467f-.065f*Ease(k);width=.49f;
                pivot=new Vector3(.025f+.034f*k,.143f,.054f);
                target=new Vector3(.11f,.154f,.067f);move=new Vector3(.095f,.03f,.03f);grab=19;release=72;
            }else if(start==223){
                denier=28;dye=Colour.Merlot;weave=Weave.Diamond;
                stance=.46f;yaw=1.75f+.44f*Ease(k);pitch=.156f;span=.472f+.03f*Ease(k);width=.55f;
                pivot=new Vector3(-.076f-.02f*k,.399f,.039f);
                target=new Vector3(-.071f,.408f,.016f);move=new Vector3(-.158f,-.038f,.014f);grab=8;release=69;
            }else{
                denier=38;dye=Colour.Noir;weave=Weave.Plain;stance=.64f;
                float dolly=Ease((j-61)/42f);
                yaw=1.38f-.26f*Ease(k);pitch=.144f-.035f*dolly;span=.315f-.139f*dolly;width=.28f-.139f*dolly;
                pivot=new Vector3(.128f-.028f*dolly,.350f,.082f);
                target=new Vector3(.105f,.351f,.074f);move=new Vector3(.161f,.019f,.029f);grab=8;release=86;
            }
            span=Mathf.Max(span,width/lens.aspect);PositionCamera();
            if(j==grab){
                var l=legs[target.x>0?0:1];Vector3 o=target+view*1.25f;
                if(l.fabric.Pick(o.x,o.y,o.z,-view.x,-view.y,-view.z,stance)){held=l;l.fabric.Grab();}
            }
            if(held!=null){
                if(j==release)Drop();
                else{
                    float gain=Ease((j-grab)/24f)*(1+.07f*Mathf.Sin((j-grab)*.146f));
                    held.fabric.Pull(move.x*gain,(move.y+.024f*Mathf.Sin((j-grab)*.116f))*gain,move.z*gain);
                }
            }
            Simulate(1/60f);Simulate(1/60f);
        }
    }
}
