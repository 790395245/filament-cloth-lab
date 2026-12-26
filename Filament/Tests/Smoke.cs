using System;
using System.IO;
using Filament;

internal static class Smoke {
    static void Check(bool ok,string label) { if(!ok)throw new Exception(label); }
    static void Validate(Membrane f){
        for(int i=0;i<f.Count;i++){
            Check(float.IsFinite(f.Strain[i])&&float.IsFinite(f.Lift[i]),"Invalid strain");
            for(int j=i*3;j<i*3+3;j++){
                Check(float.IsFinite(f.Normal[j]) && float.IsFinite(f.Pos[j]),"Invalid vertex");
                Check(Math.Abs(f.Pos[j]-f.Rest[j])<.25f,"Diverged");
            }
        }
    }
    static void Main(){
        var data=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Form.bytes"));
        int cases=0;
        foreach(int side in new[]{1,-1}){
            var f=new Membrane(data,side){Style=2};
            Check(!f.Pick(0,1.1f,1,0,0,-1,.4f),"Picked above cloth");
            foreach(float stance in new[]{.02f,.85f})
            foreach(float y in new[]{.115f,.31f,.497f,.65f}){
                float x=.052f*side;
                Check(f.Pick(x,y,1,0,0,-1,stance),"Miss "+side+" "+y);
                f.Grab();f.Pull(.141f*side,.023f,.035f);
                for(int i=0;i<24;i++)f.Step(1/60f,.65f);
                Check(f.Extension>.09f&&f.Extension<.215f&&f.Peak>.08f,"No stretch "+f.Extension);
                Validate(f);
                float e=f.Extension;
                f.Release();
                for(int i=0;i<6;i++){
                    f.Pick(.6f,.6f,1,0,0,-1,stance);
                    f.Step(1/60f,.65f);
                }
                Check(f.Extension<e*.6f,"Unstable rebound");
                Console.WriteLine($"Side {side,2}, pose {stance}, height {y} m, pull {e*100:F2} cm, after 100 ms {f.Extension*100:F2} cm");
                if(y>.2f){
                    Check(f.Pick(x,y,1,0,0,-1,stance),"Regrip");
                    f.Grab();f.Pull(-.21f*side,-.19f,.18f);
                    for(int i=0;i<8;i++)f.Step(1/30f,1);
                    Validate(f);f.Release();
                }
                for(int i=0;i<54;i++)f.Step(1/60f,.65f);
                Check(!f.Moving&&!f.Held&&f.Extension==0,"Did not settle");
                for(int i=0;i<f.Count*3;i++)Check(f.Pos[i]==f.Rest[i],"Rest drift");
                cases++;
            }
            Check(f.Pick(.048f*side,.7f,.125f,0,-1,0,.36f),"Foot miss");
            f.Grab();f.Pull(.02f*side,.101f,.04f);
            for(int i=0;i<22;i++)f.Step(1/48f,0);
            Check(f.Extension>.055f,"Foot did not lift");Validate(f);
            f.Reset();cases++;
            float midX=side*.061f;
            var clean=(float[])f.Rest.Clone();
            Check(f.Pick(midX,.332f,1,0,0,-1,.65f),"Calf miss");
            f.Grab();f.Pull(.159f*side,.025f,.016f);
            for(int j=0;j<35;j++){
                f.Step(.016f,.6f);
                f.SetRun(f.CenterU,f.CenterV,(j+1)*.027f);
            }
            Validate(f);
            f.Release();
            for(int j=0;j<47;j++)f.Step(1/60f,.6f);
            Check(!f.Moving&&f.RunSize>.90f,"Run should survive release");
            int changed=0;
            for(int j=0;j<clean.Length;j++)if(Math.Abs(clean[j]-f.Rest[j])>.0001f)changed++;
            Check(changed>10&&changed<2500,"Unexpected damaged region");
            Check(!f.Pick(midX,.332f,1,0,0,-1,.65f),"Empty area is still grabbable");
            Check(f.Pick(midX,.377f,1,0,0,-1,.65f),"Edge pickup");
            f.Grab();f.Pull(.14f*side,.035f,.03f);
            for(int j=0;j<9;j++)f.Step(.016f,.65f);
            Validate(f);f.Reset();
            f.SetRun(0,0,0);Validate(f);
            Check(f.Pick(midX,.332f,1,0,0,-1,.65f),"Missing cloth after repair");
            for(int j=0;j<clean.Length;j++)Check(Math.Abs(clean[j]-f.Pos[j])<.000001f,"Repair drift");
            cases+=3;
        }
        for(int pose=0;pose<3;pose++)foreach(int side in new[]{1,-1}){
            var f=new Membrane(data,side){Style=pose};
            foreach(float t in new[]{.08f,.88f}){
                f.Pose(t);
                // Aim through the transformed middle of the shin.
                float[] m=f.Rig;
                float x=m[24]*.009f+m[25]*.322f+m[27];
                float y=m[28]*.009f+m[29]*.322f+m[31];
                Check(f.Pick(x,y,1,0,0,-1,t),"Miss in pose "+pose);
                f.Grab();f.Pull(.086f*side,.021f,.073f);
                for(int j=0;j<12;j++)f.Step(1/60f,.64f);
                Validate(f);
                Check(f.Extension>.046f&&f.Extension<.17f,"Stretch in pose "+pose);
                f.Release();
                for(int j=0;j<27;j++)f.Step(1/30f,.64f);
                Check(!f.Held&&!f.Moving&&f.Extension==0,"Settle in pose "+pose);
                cases++;
            }
        }
        // Shoot a ray through the actual hinge for every stance.
        // Check the patella in the direction halfway between shin and thigh.
        for(int pose=0;pose<3;pose++)
        foreach(float t in new[]{0f,.5f,1f}){
            var f=new Membrane(data,-1){Style=pose};
            f.Pose(t);
            var m=f.Rig;
            float[] pivot=new float[3],axis=new float[3];
            for(int j=0;j<3;j++){
                int k=24+4*j;
                pivot[j]=m[k+1]*.494f+m[k+2]*.018f+m[k+3];
                float other=m[k+13]*.494f+m[k+14]*.018f+m[k+15];
                Check(Math.Abs(pivot[j]-other)<.00001f,"Disconnected knee joint");
                axis[j]=m[k+2]+m[k+14];
            }
            float norm=(float)Math.Sqrt(axis[0]*axis[0]+axis[1]*axis[1]+axis[2]*axis[2]);
            for(int j=0;j<3;j++)axis[j]/=norm;
            Check(f.Pick(pivot[0]+.14f*axis[0],pivot[1]+.14f*axis[1],pivot[2]+.14f*axis[2],
                      -axis[0],-axis[1],-axis[2],t),"Kneecap miss");
            float depth=.14f-f.Hit;
            Check(depth>.048f&&depth<.068f,"Knee thickness "+depth);
            Check(f.Pick(-1,pivot[1],pivot[2],1,0,0,t),"Side grip miss");
            f.Grab();f.Pull(-.035f,-.033f,.103f);
            for(int j=0;j<16;j++)f.Step(1/60f,.65f);
            Validate(f);
            Check(f.Extension>.047f&&f.Extension<.19f,"Grip at knee");
            f.Release();
            for(int j=0;j<48;j++)f.Step(1/45f,.65f);
            Check(f.Extension==0&&!f.Moving,"Knee recoil failed");
            Console.WriteLine($"Pose {3+pose*2}, phase {t}, anterior depth {depth*1000:F1} mm");
            cases++;
        }
        Console.WriteLine($"PASS {cases} cases");
    }
}
