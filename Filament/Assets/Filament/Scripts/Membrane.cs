// Filament fabric solver. Uses only System for independent numerical tests.
using System;
using System.IO;
namespace Filament
{
    public sealed class Membrane
    {
        public int N, Rings, Start, Count;
        public float[] Length, Form, RefN, Rest, Pos, Normal, Strain, Lift;
        float[] dist, heapKey, offset, projected;
        const int W=32,H=81,Q=W*H;
        int[] map=new int[Q],ea=new int[Q*6],eb=new int[Q*6],list=new int[Q*6],pool=new int[Q];
        float[] restLen=new float[Q*6],compliance=new float[Q*6],lambda=new float[Q*6];
        float[] vel=new float[3*Q],p=new float[3*Q],before=new float[3*Q],mass=new float[Q],goal=new float[3*Q];
        int edgeCount,ipCount,linkCount,grip;
        bool[] rolled,severed=new bool[Q*6];
        float[] ridge,tangent;
        public int Style;
        public float[] Rig=new float[56];
        public float Side,Hit,CenterU,CenterV;
        float elapsed,leftover;
        int[] heap, active;
        int heapSize, activeCount, seed;
        public bool Held, Moving;
        public float X, Y, Z, Nx, Ny, Nz, Extension, Peak;
        float goalX, goalY, goalZ;
        public Membrane(byte[] data,float side=1)
        {
            Side=side;
            using (var f = new BinaryReader(new MemoryStream(data)))
            {
                if(f.ReadUInt32()!=0x324d4c46) throw new InvalidDataException("Expected FLM2.");
                N=f.ReadInt32(); Rings=f.ReadInt32(); Start=f.ReadInt32(); Count=N*Rings;
                Length=new float[Rings];offset=new float[Count];projected=new float[Count*3];
                if(N!=96 || Rings!=241)throw new InvalidDataException();
                Form=new float[Count*3]; RefN=new float[Count*3];
                for(int r=0;r<Rings;r++) Length[r]=f.ReadSingle();
                for(int i=0;i<Count;i++) {
                    for(int c=0;c<3;c++) Form[i*3+c]=f.ReadSingle();
                    for(int c=0;c<3;c++) RefN[i*3+c]=f.ReadSingle();
                    offset[i]=f.ReadSingle();
                }
            }
            Rest=new float[Count*3]; Pos=new float[Count*3]; Normal=new float[Count*3];
            rolled=new bool[Count];ridge=new float[Count];tangent=new float[Count];
            Lift=new float[Count];  Strain=new float[Count]; dist=new float[Count]; active=new int[Count];
            heap=new int[8*Count+2]; heapKey=new float[8*Count+2];
            Init();
        }
        // A 32 x 81 closed grid is coupled to the 96 x 241 render shell.
        void Edge(int a,int b,float softness){
            int e=edgeCount++;
            ea[e]=a;eb[e]=b;compliance[e]=softness;
            int j=map[a]*3,k=map[b]*3;
            float x=Rest[j]-Rest[k],y=Rest[j+1]-Rest[k+1],z=Rest[j+2]-Rest[k+2];
            restLen[e]=(float)Math.Sqrt(x*x+y*y+z*z);
        }
        void Init(){
            for(int i=0;i<Count;i++)
                for(int c=0;c<3;c++)Rest[3*i+c]=Form[3*i+c]+offset[i]*RefN[3*i+c];
            for(int i=0;i<Q;i++)map[i]=(int)(i/W)*3*N+i%W*3;
            edgeCount=0;
            for(int i=0;i<Q;i++){
                int r=(int)(i/W)*W,j=i%W;
                Edge(i,r+(j+1)%W,.00023f);
                Edge(i,r+(j+2)%W,.00069f);
                if(i+W<Q){
                    Edge(i,i+W,.00028f);
                    Edge(i,r+W+(j+1)%W,.00058f);
                    Edge(i,r+W+(j+W-1)%W,.00058f);
                }
                if(i+2*W<Q)Edge(i,i+2*W,.00091f);
            }
            Reset();
        }
        public void Reset(){
            Held=Moving=false;tearTime=0;
            activeCount=0;ipCount=0;seed=-1;
            Extension=Peak=elapsed=leftover=goalX=goalY=goalZ=0;
            for(int i=0;i<Count*3;i++)Pos[i]=Rest[i];
            for(int i=0;i<Count;i++){Strain[i]=Lift[i]=0;Recompute(i);}
            for(int i=0;i<Q;i++){
                mass[i]=0;
                for(int c=0;c<3;c++){p[i*3+c]=Rest[map[i]*3+c];vel[i*3+c]=0;}
            }
        }
        // Skin, knit and ray picker use the same four transforms. Distances in metres.
        // The foot pivots at the metatarsals. The calf frame is attached to the
        // rotated ankle, and the thigh frame follows the resulting knee position.
        void Bone(int k,float ox,float oy,float oz,float wx,float wy,float wz,float yaw,float pitch,float lean){
            float a=(float)Math.Sqrt(1-yaw*yaw),b=(float)Math.Sqrt(1-pitch*pitch),c=(float)Math.Sqrt(1-lean*lean);
            Rig[k]=Side*c*a;Rig[k+1]=c*yaw*pitch+lean*b;Rig[k+2]=c*yaw*b-lean*pitch;
            Rig[k+4]=-Side*lean*a;Rig[k+5]=c*b-lean*yaw*pitch;Rig[k+6]=-c*pitch-lean*yaw*b;
            Rig[k+8]=-Side*yaw;Rig[k+9]=a*pitch;Rig[k+10]=a*b;
            Rig[k+3]=wx-Rig[k]*ox-Rig[k+1]*oy-Rig[k+2]*oz;
            Rig[k+7]=wy-Rig[k+4]*ox-Rig[k+5]*oy-Rig[k+6]*oz;
            Rig[k+11]=wz-Rig[k+8]*ox-Rig[k+9]*oy-Rig[k+10]*oz;
        }
        float Joint(int k,float x,float y,float z){
            return Rig[k]*x+Rig[k+1]*y+Rig[k+2]*z+Rig[k+3];
        }
        // Foot and shin rotations are given as the sine of the joint angle.
        // The last two vectors describe the contact patch and skirt alignment.
        public void Pose(float stance) {
            bool left=Side<0;
            float q=stance;
            // Dense rig indices 0, 1, 2 correspond to the user keys 3, 5, 7.
            float yaw,px,pz,heel,flex,incline,toeOut,thigh,hip,shift,rise,tilt,sway;
            float py=0,ball=0;
            if(Style==0){
                // Side extension: planted left heel and a light right toe.
                yaw=left?-.18f:.615f;
                px=left?-.115f:.287f;pz=left?.171f:.049f;
                heel=left?0:.354f+.205f*q;
                flex=left?.036f+.017f*q:.097f+.061f*q;
                incline=left?-.001f-.016f*q:-.448f+.023f*q;
                toeOut=left?-.092f:.248f;
                thigh=left?-.11f:-.173f-.083f*q;
                hip=left?-.095f-.021f*q:-.043f-.17f*q;
                shift=-.036f-.007f*q;rise=-.009f;tilt=-.072f-.043f*q;sway=.016f;
            }else if(Style==1){
                // Demi-pointe: both metatarsal pads remain on the ground.
                yaw=Side*.309f;
                px=Side*.118f;pz=left?.093f:.14f;
                heel=.312f+.321f*q+(left?.028f:0);
                flex=(left?.043f:.009f)+.026f*q;
                incline=left?.055f:-.054f;
                toeOut=Side*.148f;
                thigh=(left?-.119f:-.092f)-.067f*q;
                hip=Side*.087f+.037f*(q-.5f);
                shift=.009f*(q-.5f);rise=.031f+.036f*q;tilt=.012f+.021f*q;sway=.024f+.019f*q;
            }else{
                // Planted, parallel feet. Both knees relax together above the insteps.
                float drift=q-.5f;
                yaw=Side*.020f;
                px=Side*.040f;pz=.142f;
                heel=0;ball=0;
                flex=.018f+.022f*q;
                incline=Side*.0478f+.014f*drift;
                toeOut=Side*.010f;
                thigh=-.068f-.029f*q;
                hip=Side*.077f+.016f*drift;
                shift=.011f*drift;rise=-.002f*q;tilt=.024f*drift;sway=.009f;
            }
            Bone(0,0,0,.141f,px,py,pz,yaw,ball,0);
            Bone(12,0,0,.141f,px,py,pz,yaw,heel,0);
            float ax=Joint(12,.008f,.078f,0),ay=Joint(16,.008f,.078f,0),az=Joint(20,.008f,.078f,0);
            Bone(24,.008f,.078f,0,ax,ay,az,toeOut,flex,incline);
            float kx=Joint(24,0,.494f,.018f),ky=Joint(28,0,.494f,.018f),kz=Joint(32,0,.494f,.018f);
            Bone(36,0,.494f,.018f,kx,ky,kz,toeOut*.39f,thigh,hip);
            Rig[48]=px;Rig[49]=pz;Rig[50]=yaw;Rig[51]=heel;
            Rig[52]=shift;Rig[53]=rise;Rig[54]=tilt;Rig[55]=sway;
        }
        static float ramp(float v){
            float x=Math.Min(1,Math.Max(0,v));
            return x*x*(3-2*x);
        }
        // The fold is distributed over a longer span behind the joint.
        // The front follows the patella and keeps its depth in a deep bend.
        float KneeWeight(float y,float z){
            float width=.224f-.072f*ramp((z+.021f)/.082f);
            return ramp(.5f+(y-.494f)/width);
        }
        void Project(float stance) {
            Pose(stance);
            float bend=Math.Max(0,1-Rig[25]*Rig[37]-Rig[29]*Rig[41]-Rig[33]*Rig[45]);
            float bx=Rig[26]+Rig[38],by=Rig[30]+Rig[42],bz=Rig[34]+Rig[46];
            float extent=bend/(float)Math.Sqrt(bx*bx+by*by+bz*bz);
            for(int i=0;i<Count;i++){
                int a=i*3;
                float x=Pos[a],y=Pos[a+1],z=Pos[a+2];
                float y0=Form[a+1],z0=Form[a+2];
                // Integrate the smoothstep along the arc instead of blending two
                // rigid planes. The upper foot needs a broader radius than the sole.
                float radius=.009f+.039f*ramp((y0-.001f)/.034f);
                float t=Math.Max(-1,Math.Min(1,(z0-.141f)/radius));
                float toe=.5f-t*(.75f-.25f*t*t);
                float hArc=1-t*t;
                float arc=.1875f*radius*hArc*hArc;
                float ankle=ramp((y0-.055f)/.075f);
                float knee=KneeWeight(y0,z0);
                float push=0,lateral=0;
                if(y0>.38f&&y0<.61f){
                    float h=(y0-.489f)/.055f,w=(Form[a]+.004f)/.025f;
                    float hBack=(y0-.496f)/.077f;
                    float fold=(1-ramp((z0+.032f)/.064f))*.018f*(float)Math.Exp(-hBack*hBack);
                    float cap=ramp((z0-.002f)/.061f)*(.015f+.0075f*(float)Math.Exp(-w*w))*(float)Math.Exp(-h*h);
                    push=extent*4*knee*(1-knee)*(cap-fold);
                    float hi=(y0-.508f)/.024f,lo=(y0-.478f)/.017f,depth=(z0-.026f)/.034f;
                    float sideRelief=.0031f*(float)Math.Exp(-hi*hi)-.0024f*(float)Math.Exp(-lo*lo);
                    lateral=bend*4*knee*(1-knee)*(Form[a]+.004f)/.048f*sideRelief*(float)Math.Exp(-depth*depth);
                }
                for(int j=0;j<3;j++){
                    int k=j*4;
                    float v=Joint(k,x,y,z);
                    v+=(Joint(k+12,x,y,z)-v)*toe+(Rig[k+2]-Rig[k+14])*arc;
                    v+=(Joint(k+24,x,y,z)-v)*ankle;
                    v+=(Joint(k+36,x,y,z)-v)*knee;
                    projected[a+j]=v+push*(Rig[k+26]+Rig[k+38])+.5f*lateral*(Rig[k+24]+Rig[k+36]);
                }
            }
        }
        // Fixed storage shared by interaction, cloth constraints and the two
        // material passes. U wraps around the back seam, V is knit length.
        public const int MaxRuns=16; // matches _Wounds in Filament.shader
        public const float BreakSize=.91f;
        public readonly struct Run {
            public readonly float U,V,Size,Slope,Height,Breadth;
            internal Run(float u,float v,float size,float side){
                U=u;V=v;Size=size;
                Slope=side*.062f+.188f*(float)Math.Sin(59*u+41*v);
                Height=(.26f+.74f*size)*ramp(size/.19f);
                Breadth=(.39f+.61f*ramp((size-.04f)/.89f))*(.43f+.57f*size);
            }
            public float CourseX(float u,float y){
                float x=u-U;
                if(x>.5f)x-=1;
                if(x<-.5f)x+=1;
                return x*249-Slope*Math.Max(-18f*Height,Math.Min(20f*Height,y));
            }
        }
        readonly Run[] runs=new Run[MaxRuns];
        public int RunCount {get;private set;}
        public int OpenCount {get;private set;}
        public int RunVersion {get;private set;}
        float tearTime;
        public Run GetRun(int index){
            if((uint)index>=(uint)RunCount)throw new ArgumentOutOfRangeException(nameof(index));
            return runs[index];
        }
        public Run[] SaveRuns(){
            var copy=new Run[RunCount];
            Array.Copy(runs,copy,RunCount);
            return copy;
        }
        public void RestoreRuns(Run[] saved){
            if(saved.Length>MaxRuns)throw new ArgumentException("Too many runs",nameof(saved));
            tearTime=0;
            if(saved.Length==0&&RunCount==0)return;
            RunCount=saved.Length;OpenCount=0;
            for(int k=0;k<RunCount;k++){
                var r=saved[k];
                runs[k]=new Run(r.U,r.V,r.Size,Side);
                if(r.Size>=BreakSize)OpenCount++;
            }
            RebuildDamage();
        }
        public void Repair(){RestoreRuns(Array.Empty<Run>());}

        bool Open(int i){
            float v=Length[i/N],u=(i%N)/(float)N;
            for(int k=0;k<RunCount;k++){
                ref readonly var r=ref runs[k];
                float y=(v-r.V)*727;
                if(r.Size>=.31f && Math.Abs(y)<10*r.Size && Math.Abs(r.CourseX(u,y))<6.3f*r.Size)return true;
            }
            return false;
        }
        // Only a grip on the lip of a tear should extend it. A grip on a long
        // dropped stitch above or below it can still make a separate opening.
        int FindRun(float u,float v){
            int nearest=-1;
            float best=1;
            for(int k=0;k<RunCount;k++){
                ref readonly var r=ref runs[k];
                float y=(v-r.V)*727;
                float dy=y/(5f+(y<0?23f:17f)*r.Height);
                if(Math.Abs(dy)>=1)continue;
                float dx=(r.CourseX(u,y)+.107f*y)/(4f+12.6f*r.Breadth);
                float d=dx*dx+dy*dy;
                if(d<best){best=d;nearest=k;}
            }
            return nearest;
        }
        // True only on the first breakthrough of this particular tear.
        // Growing an old rim never removes a different cut at capacity.
        public bool GrowRun(float u,float v,float increase){
            if(increase<=0)return false;
            return GrowAt(FindRun(u,v),u,v,increase);
        }
        bool GrowAt(int k,float u,float v,float increase){
            float size=0;
            if(k<0){
                if(RunCount==MaxRuns)return false;
                k=RunCount++;
            }else{
                var old=runs[k];u=old.U;v=old.V;size=old.Size;
                if(size>=1.6f)return false;
            }
            float next=Math.Min(1.6f,size+increase);
            runs[k]=new Run(u,v,next,Side);
            bool opened=size<BreakSize&&next>=BreakSize;
            if(opened)OpenCount++;
            RebuildDamage();
            return opened;
        }
        public bool AdvanceTear(float dt){
            if(!Held||Extension<=.108f){tearTime=0;return false;}
            tearTime+=dt;
            if(tearTime<=.29f)return false;
            int k=FindRun(CenterU,CenterV);
            float increase=dt*(k<0||runs[k].Size<.29f?1.08f:1.76f);
            // A new site begins with a visible ladder, even on a fast frame.
            return GrowAt(k,CenterU,CenterV,k<0?.085f+increase:increase);
        }
        // Accumulate the union of the cut constraints. Use the strongest local
        // roll where lips meet so the offsets do not stack or drift over time.
        void RebuildDamage(){
            RunVersion++;
            Array.Clear(ridge,0,Count);
            Array.Clear(severed,0,edgeCount);
            for(int k=0;k<RunCount;k++){
                ref readonly var run=ref runs[k];
                for(int row=0;row<Rings;row++){
                    float y=(Length[row]-run.V)*727;
                    float ey=Math.Abs(y)/(y<0?23:17);
                    float fade=ramp((run.Height*1.18f-ey)*2.6f)*ramp(run.Size/.35f);
                    if(fade==0)continue;
                    float width=9.6f*run.Breadth*(float)Math.Sqrt(Math.Max(0,1-ey/Math.Max(run.Height,.001f)));
                    for(int col=0;col<N;col++){
                        int i=row*N+col;
                        float x=run.CourseX(col/(float)N,y);
                        float edge=Math.Abs(x)-width;
                        if(Math.Abs(edge)>=16)continue;
                        float seam=fade*ramp((16-Math.Abs(edge))*.073f);
                        float h=.00183f*seam*(.8f+.20f*(float)Math.Sin(y*.48f+x*.62f))/(1+.125f*edge*edge);
                        if(h<=ridge[i])continue;
                        ridge[i]=h;tangent[i]=.00196f*seam*Math.Max(-1,Math.Min(1,x*.3f));
                    }
                }
                if(run.Size<.24f)continue;
                // Edges were emitted in row order. Only examine rows within
                // reach, plus the two preceding rows for bending constraints.
                for(int e=0;e<edgeCount;e++){
                    int a=map[ea[e]],b=map[eb[e]];
                    float ya=(Length[a/N]-run.V)*727;
                    if(ya>run.Height*17)break;
                    float yb=(Length[b/N]-run.V)*727;
                    if(Math.Abs(ya+yb)>run.Height*34)continue;
                    float x0=run.CourseX((a%N)/(float)N,ya);
                    float x1=run.CourseX((b%N)/(float)N,yb);
                    if(Math.Abs(x1-x0)<23&&((x0<0)!=(x1<0)))severed[e]=true;
                }
            }
            int first=Count,last=-1;
            for(int i=0;i<Count;i++){
                if(ridge[i]==0&&!rolled[i])continue;
                int a=i*3,l=(i%N==0?i+N-1:i-1)*3,r=(i%N==N-1?i-N+1:i+1)*3;
                float tx=Form[r]-Form[l],ty=Form[r+1]-Form[l+1],tz=Form[r+2]-Form[l+2];
                float t=ridge[i]==0?0:tangent[i]/(float)Math.Sqrt(tx*tx+ty*ty+tz*tz+1e-10f);
                for(int c=0;c<3;c++){
                    int j=a+c;
                    float val=Form[j]+(offset[i]+ridge[i])*RefN[j]+(Form[r+c]-Form[l+c])*t;
                    float diff=val-Rest[j];
                    Pos[j]=Moving?Pos[j]+diff:val;
                    Rest[j]=val;
                }
                rolled[i]=ridge[i]>0;
                first=Math.Min(first,i);last=Math.Max(last,i);
            }
            if(last>=first)
                for(int i=Math.Max(0,first-2*N);i<Math.Min(Count,last+2*N+1);i++)Recompute(i);
        }
        // Ray/triangle picking is performed on the live shell. No collider cooking.
        public bool Pick(float ox,float oy,float oz,float rx,float ry,float rz,float stance) {
            Project(stance);
            float best=1e6f;
            seed=-1;
            for(int i=Start*N;i<Count-N;i++){
                int j=(i%N==N-1)?i+1-N:i+1;
                for(int k=0;k<2;k++){
                    int a=(k==0?i:j+N)*3, b=(k==0?j:i+N)*3, c=(k==0?i+N:j)*3;
                    float ux=projected[b]-projected[a],uy=projected[b+1]-projected[a+1],uz=projected[b+2]-projected[a+2];
                    float wx=projected[c]-projected[a],wy=projected[c+1]-projected[a+1],wz=projected[c+2]-projected[a+2];
                    float px=ry*wz-rz*wy,py=rz*wx-rx*wz,pz=rx*wy-ry*wx;
                    float d=ux*px+uy*py+uz*pz;
                    if(d*Side<1e-11f) continue;
                    float ax=ox-projected[a],ay=oy-projected[a+1],az=oz-projected[a+2];
                    float s=(ax*px+ay*py+az*pz)/d;
                    if(s<0||s>1) continue;
                    float qx=ay*uz-az*uy,qy=az*ux-ax*uz,qz=ax*uy-ay*ux;
                    float t=(qx*rx+qy*ry+qz*rz)/d;
                    if(t<0||s+t>1) continue;
                    float len=(qx*wx+qy*wy+qz*wz)/d;
                    if(len<0||len>=best||oy+ry*len>.703f) continue;
                    int point=(int)((s+t+Math.Max(s,t)<=1.0001f?a:(s+.0001f>=t?b:c))/3);
                    if(Open(point))continue;
                    best=len;
                    // Tie break consistently at a shared edge or the centroid.
                    seed=point;
                }
            }
            if(seed<0) return false;
            Hit=best;X=ox+rx*best;Y=oy+ry*best;Z=oz+rz*best;
            Nx=RefN[seed*3];Ny=RefN[seed*3+1];Nz=RefN[seed*3+2];
            return true;
        }
        void Push(int id,float cost) {
            int i=++heapSize;
            while(i>1 && heapKey[i>>1]>cost){
                heapKey[i]=heapKey[i>>1];heap[i]=heap[i>>1];i>>=1;
            }
            heapKey[i]=cost;heap[i]=id;
        }
        int Pop(){
            int id=heap[1],v=heap[heapSize],i=1;
            float key=heapKey[heapSize--];
            while((i<<1)<=heapSize){
                int k=i<<1;
                if(k<heapSize && heapKey[k+1]<heapKey[k])k++;
                if(heapKey[k]>=key)break;
                heap[i]=heap[k];heapKey[i]=heapKey[k];i=k;
            }
            heap[i]=v;heapKey[i]=key;
            return id;
        }
        // A truncated distance field on the surface. Wrap at the back seam,
        // and allow slightly more reach along the warp than across the weft.
        public void Grab() {
            if(seed<Start*N)return;
            grip=seed;tearTime=0;
            for(int k=0;k<activeCount;k++){
                int i=active[k];
                for(int c=0;c<3;c++)Pos[i*3+c]=Rest[i*3+c];
                Strain[i]=0;Lift[i]=0;
            }
            for(int k=0;k<activeCount;k++)Recompute(active[k]);
            elapsed=leftover=0;goalX=goalY=goalZ=0;
            Held=Moving=true;
            activeCount=0;
            CenterU=(seed%N)/96f;CenterV=Length[(int)(seed/N)];
            heapSize=0;
            for(int i=0;i<Count;i++)dist[i]=1e6f;
            dist[seed]=0;Push(seed,0);
            while(heapSize>0){
                float cost=heapKey[1];
                int i=Pop();
                if(cost>dist[i])continue;
                active[activeCount++]=i;
                int col=i%N;
                for(int y=-1;y<=1;y++)for(int x=-1;x<=1;x++){
                    if(x==0 && y==0)continue;
                    int j=i+y*N+x;
                    if(col+x<0)j+=N;
                    if(col+x>=N)j-=N;
                    if(j<Start*N||j>=Count)continue;
                    float a=Rest[i*3]-Rest[j*3],b=Rest[i*3+1]-Rest[j*3+1],c=Rest[i*3+2]-Rest[j*3+2];
                    float w=cost+(float)Math.Sqrt(a*a+b*b+c*c)*(x==0?.93f:(y==0?1.14f:1.015f));
                    if(w<.245f && w<dist[j]-1e-7f){
                        dist[j]=w;Push(j,w);
                    }
                }
            }
            ipCount=linkCount=0;
            for(int i=0;i<Q;i++){
                int j=map[i];
                mass[i]=dist[j]<.219f && Rest[3*j+1]<.72f?1:0;
                if(mass[i]>0)pool[ipCount++]=i;
                else for(int c=0;c<3;c++){p[i*3+c]=Rest[3*j+c];vel[i*3+c]=0;}
            }
            for(int e=0;e<edgeCount;e++)
                if(mass[ea[e]]+mass[eb[e]]>0)list[linkCount++]=e;
        }
        public void Pull(float x,float y,float z) {
            // Invert the same blended basis used to place the gripped vertex.
            // This avoids a change in pull direction at the centre of the knee.
            int idx=grip*3;
            int k=Form[idx+1]<.10f?12:24;
            float t=k==12?0:KneeWeight(Form[idx+1],Form[idx+2]);
            float a=Rig[k]+t*(Rig[k+12]-Rig[k]);
            float b=Rig[k+1]+t*(Rig[k+13]-Rig[k+1]);
            float c=Rig[k+2]+t*(Rig[k+14]-Rig[k+2]);
            float d=Rig[k+4]+t*(Rig[k+16]-Rig[k+4]);
            float e=Rig[k+5]+t*(Rig[k+17]-Rig[k+5]);
            float g=Rig[k+6]+t*(Rig[k+18]-Rig[k+6]);
            float i=Rig[k+8]+t*(Rig[k+20]-Rig[k+8]);
            float j=Rig[k+9]+t*(Rig[k+21]-Rig[k+9]);
            float l=Rig[k+10]+t*(Rig[k+22]-Rig[k+10]);
            float det=a*(e*l-g*j)+b*(g*i-d*l)+c*(d*j-e*i);
            float tx=(x*(e*l-g*j)+y*(c*j-b*l)+z*(b*g-c*e))/det;
            float ty=(x*(g*i-d*l)+y*(a*l-c*i)+z*(c*d-a*g))/det;
            z=(x*(d*j-e*i)+y*(b*i-a*j)+z*(a*e-b*d))/det;x=tx;y=ty;
            float h=x*Nx+y*Ny+z*Nz;
            float lift=Math.Max(0,.45f*(float)Math.Sqrt(x*x+y*y+z*z)-h);
            x+=lift*Nx;y+=lift*Ny;z+=lift*Nz;
            float f=Math.Min(1,.212f/Math.Max(.0001f,(float)Math.Sqrt(x*x+y*y+z*z)));
            goalX=x*f;goalY=y*f;goalZ=z*f;
        }
        public void Release(){Held=false;tearTime=0;goalX=goalY=goalZ=0;elapsed=0;}
        // XPBD distance constraints. Independent multipliers for warp,
        // weft, shear and second-neighbour bending approximations.
        void Integrate(float dt,float elasticity) {
            float travel=(float)Math.Sqrt(goalX*goalX+goalY*goalY+goalZ*goalZ);
            float radius=Math.Min(.207f,.068f+.98f*travel);
            for(int k=0;k<ipCount;k++){
                int id=pool[k],i=map[id],a=i*3,b=id*3;
                float nx=RefN[a],ny=RefN[a+1],nz=RefN[a+2];
                float same=Math.Min(1,Math.Max(0,(nx*Nx+ny*Ny+nz*Nz+.30f)*1.08f));
                float t=Math.Min(1,Math.Max(0,(dist[i]-.0065f)/radius));
                float w=(1-t)*(1-t)*(1+.59f*t)*same*same*(3-2*same);
                float h=goalX*nx+goalY*ny+goalZ*nz;
                float touch=Math.Min(1,Math.Max(.0f,h*13+.69f));
                float gap=Math.Max(0,h);
                goal[b]=w*((goalX-h*nx)*touch+nx*gap);
                goal[b+1]=w*((goalY-h*ny)*touch+ny*gap);
                goal[b+2]=w*((goalZ-h*nz)*touch+nz*gap);
                float ankle=Math.Min(1,Math.Max(0,(.28f-Rest[a+1])*5));
                float omega=Held?73+22*same:(17+elasticity*21)*(1-.22f*ankle+.12f*ny);
                float drag=1/(1+dt*(Held?66:17+12*elasticity-3*ankle));
                float pin=Held?Math.Max(0,1-dist[i]/.022f):0;
                float k2=omega*omega*dt*dt;
                for(int c=0;c<3;c++){
                    before[b+c]=p[b+c];
                    float wanted=Rest[a+c]+goal[b+c];
                    float pred=p[b+c]+vel[b+c]*drag*dt;
                    float k3=k2+pin*pin*7;
                    p[b+c]=(pred+k3*wanted)/(1+k3);
                }
            }
            for(int k=0;k<linkCount;k++)lambda[list[k]]=0;
            for(int it=0;it<4;it++){
                for(int k=0;k<linkCount;k++){
                    int e=list[it%2==0?k:linkCount-1-k];
                    if(severed[e])continue;
                    int a=ea[e]*3,b=eb[e]*3;
                    float x=p[a]-p[b],y=p[a+1]-p[b+1],z=p[a+2]-p[b+2];
                    float len=(float)Math.Sqrt(x*x+y*y+z*z+1e-14f);
                    float alpha=compliance[e]/(dt*dt);
                    float m=mass[ea[e]],n=mass[eb[e]];
                    float dl=(restLen[e]-len-alpha*lambda[e])/(m+n+alpha);
                    lambda[e]+=dl;
                    float l=dl/len;
                    p[a]+=x*l*m;p[a+1]+=y*l*m;p[a+2]+=z*l*m;
                    p[b]-=x*l*n;p[b+1]-=y*l*n;p[b+2]-=z*l*n;
                }
                for(int k=0;k<ipCount;k++){
                    int id=pool[k],i=map[id],a=3*i,b=3*id;
                    float h=Math.Min(0,(p[b]-Rest[a])*RefN[a]+(p[b+1]-Rest[a+1])*RefN[a+1]+(p[b+2]-Rest[a+2])*RefN[a+2]);
                    p[b]-=h*RefN[a];p[b+1]-=h*RefN[a+1];p[b+2]-=h*RefN[a+2];
                    p[b+1]=Math.Max(.0002f,p[b+1]);
                    // Guard the space occupied by the opposing leg.
                    float block=Math.Min(1,Math.Max(0,1-Math.Abs(p[b+2]-.02f)*6));
                    float limit=-.162f+block*(.051f+.027f*Math.Min(1,p[b+1]*1.47f));
                    p[b]=Math.Max(p[b],Math.Min(Rest[a],limit));
                }
            }
            for(int k=0;k<ipCount;k++){
                int id=pool[k],i=map[id],a=3*i,b=3*id;
                float normalV=0;
                for(int c=0;c<3;c++){
                    vel[b+c]=(p[b+c]-before[b+c])/dt;
                    normalV+=vel[b+c]*RefN[a+c];
                }
                float h=(p[b]-Rest[a])*RefN[a]+(p[b+1]-Rest[a+1])*RefN[a+1]+(p[b+2]-Rest[a+2])*RefN[a+2];
                if(h<.00012f && normalV<0)
                    for(int c=0;c<3;c++)vel[b+c]=.53f*vel[b+c]-.65f*RefN[a+c]*normalV;
            }
        }
        float Bspline(int i,float t){
            if(i==0)return (1-t)*(1-t)*(1-t)/6;
            if(i==1)return (4-6*t*t+3*t*t*t)/6;
            if(i==2)return (1+3*t+3*t*t-3*t*t*t)/6;
            return t*t*t/6;
        }
        void ProjectShell(){
            for(int k=0;k<activeCount;k++){
                int i=active[k],a=i*3,row=(int)(i/N),col=i%N;
                int y=(int)(row/3),x=(int)(col/3);
                float u=(col%3)/3f,v=(row%3)/3f;
                float dx=0,dy=0,dz=0;
                for(int t=0;t<4;t++){
                    int idx=Math.Max(0,Math.Min(H-1,y+t-1))*W;
                    float w=Bspline(t,v);
                    for(int l=0;l<4;l++){
                        int j=idx+((x+l+W-1)%W),m=3*j,b=3*map[j];
                        float q=w*Bspline(l,u);
                        dx+=q*(p[m]-Rest[b]);dy+=q*(p[m+1]-Rest[b+1]);dz+=q*(p[m+2]-Rest[b+2]);
                    }
                }
                float h=dx*RefN[a]+dy*RefN[a+1]+dz*RefN[a+2];
                // Model small radial creases in the free fabric. Fade them out at the
                // pinch, at the seam of the affected patch and at points of contact.
                float lift=Math.Max(0,h);
                float roll=0;
                if(lift>.001f&&dist[i]>.008f&&dist[i]<.172f){
                    float du=col/96f-CenterU;
                    if(du>.5f)du-=1;
                    if(du<-.5f)du+=1;
                    float dv=Length[row]-CenterV;
                    float phase=(float)Math.Atan2(du*.30f,dv);
                    float fade=Math.Min(1,(dist[i]-.008f)*29)*Math.Min(1,(.172f-dist[i])*14);
                    fade*=Math.Min(1,(lift-.001f)*68)*Math.Min(1,(.5f-Math.Abs(du))*12);
                    float angle=phase*8+(float)Math.Sin(3*phase+.26f)*.69f+dv*15;
                    roll=.00168f*fade*((float)Math.Sin(angle)+.37f*(float)Math.Cos(13*phase-dv*26));
                }
                Lift[i]=Math.Max(0,lift+roll);
                float adjust=roll-Math.Min(0,h)-(offset[i]-.00095f)*Math.Min(1,Math.Max(0,h*135));
                Pos[a]=Rest[a]+dx+adjust*RefN[a];
                Pos[a+1]=Math.Max(.0001f,Rest[a+1]+dy+adjust*RefN[a+1]);
                Pos[a+2]=Rest[a+2]+dz+adjust*RefN[a+2];
            }
            Peak=0;
            for(int k=0;k<activeCount;k++)Recompute(active[k]);
            float xx=Pos[3*grip]-Rest[3*grip],yy=Pos[3*grip+1]-Rest[3*grip+1],zz=Pos[3*grip+2]-Rest[3*grip+2];
            Extension=(float)Math.Sqrt(xx*xx+yy*yy+zz*zz);
        }
        public void Step(float delta,float elasticity){
            if(!Moving)return;
            float slice=1f/120f;
            leftover+=Math.Min(.05f,delta);
            while(leftover>=slice-.000001f){
                Integrate(slice,elasticity);leftover-=slice;elapsed+=slice;
            }
            if(!Held&&elapsed>.75f){Reset();return;}
            ProjectShell();
        }
        void Recompute(int i){
            int a=3*i;
            int l=(i%N==0?i+N-1:i-1)*3,r=(i%N==N-1?i-N+1:i+1)*3;
            int u=(i<Start*N+N?i:i-N)*3,d=(i>=Count-N?i:i+N)*3;
            float ux=Pos[r]-Pos[l],uy=Pos[r+1]-Pos[l+1],uz=Pos[r+2]-Pos[l+2];
            float vx1=Pos[d]-Pos[u],vy1=Pos[d+1]-Pos[u+1],vz1=Pos[d+2]-Pos[u+2];
            float x=uy*vz1-uz*vy1,y=uz*vx1-ux*vz1,z=ux*vy1-uy*vx1;
            float area=(float)Math.Sqrt(x*x+y*y+z*z);
            if(area<1e-10f) return;
            Normal[a]=x/area;Normal[a+1]=y/area;Normal[a+2]=z/area;
            ux=Rest[r]-Rest[l];uy=Rest[r+1]-Rest[l+1];uz=Rest[r+2]-Rest[l+2];
            vx1=Rest[d]-Rest[u];vy1=Rest[d+1]-Rest[u+1];vz1=Rest[d+2]-Rest[u+2];
            x=uy*vz1-uz*vy1;y=uz*vx1-ux*vz1;z=ux*vy1-uy*vx1;
            Strain[i]=Math.Max(-.28f,Math.Min(4,area/Math.Max(1e-10f,(float)Math.Sqrt(x*x+y*y+z*z))-1));
            Peak=Math.Max(Peak,Strain[i]);
        }
    }
}
