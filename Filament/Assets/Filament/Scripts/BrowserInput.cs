using UnityEngine;
using UnityEngine.Scripting;
using System.Runtime.InteropServices;

namespace Filament {
    public sealed partial class FilamentDemo {
        bool hover,compact;
        float pointerScale=1;
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void FilamentState(float cm,int flags,int stance);
        int lastFlags=-1,lastDistance=-1,lastPose=-1;
#endif
        void Report(bool force=false){
#if UNITY_WEBGL && !UNITY_EDITOR
            int d=Mathf.RoundToInt(1000*Mathf.Max(legs[0].fabric.Extension,legs[1].fabric.Extension));
            var right=legs[0].fabric;var left=legs[1].fabric;
            int flags=(hover?1:0)|(held!=null?2:0)|(orbit||pan?4:0)|(armed?8:0)|(pinned!=null?16:0)
                    |(idle?32:0)|(closeUp?64:0)|(clean?128:0)|(playing?256:0)|(allowRuns?512:0)
                    |(right.OpenCount+left.OpenCount>0?1024:0);
            // Each five-bit count includes developing ladders as well as open holes.
            flags|=(left.RunCount<<11)|(right.RunCount<<16)|(Membrane.MaxRuns<<21);
            if(force||flags!=lastFlags||lastDistance!=d||lastPose!=(int)pose){
                lastFlags=flags;lastDistance=d;lastPose=(int)pose;
                FilamentState(d*.1f,flags,PoseKeys[lastPose]);
            }
#endif
        }
        // Pointer coordinates arrive normalized, measured from the top left of the canvas.
        [System.Serializable,Preserve]
        sealed class Packet {
            public string op="";
            public float x=0,y=0,v=0;
            public int i=0;
        }
        [Preserve]
        public void Browser(string message){
            if(!enabled||!lens||message==null||message.Length>384)return;
            var a=JsonUtility.FromJson<Packet>(message);
            if(a==null||!float.IsFinite(a.x)||!float.IsFinite(a.y)||!float.IsFinite(a.v))return;
            if(playing&&a.op!="stop"&&a.op!="layout")return;
            Vector2 p=new Vector2(a.x*Screen.width,a.y*Screen.height);
            switch(a.op){
                case "down": BeginPointer(p,a.i);break;
                case "move": MovePointer(p);break;
                case "up": Drop();hover=false;break;
                case "leave": hover=false;break;
                case "zoom":Zoom(p,Mathf.Clamp(a.v,.5f,2));break;
                case "layout":
                    compact=a.i!=0;pointerScale=Mathf.Max(1,a.v)/Mathf.Max(1,Screen.height);
                    PositionCamera();break;
                case "stance":
                    int index=System.Array.IndexOf(PoseKeys,a.i);
                    if(index>=0)ChangePose(index);
                    break;
                case "dye": dye=(Colour)Mathf.Clamp(a.i,0,Dyes.Length-1);break;
                case "weave": weave=(Weave)Mathf.Clamp(a.i,0,2);break;
                case "density": denier=Mathf.Clamp(a.v,10,100);break;
                case "gloss": gloss=Mathf.Clamp01(a.v);break;
                case "return": returnSpeed=Mathf.Clamp01(a.v);break;
                case "idle": idle=!idle;break;
                case "rip": allowRuns=!allowRuns;break;
                case "pin":Latch();break;
                case "clean": clean=!clean;PositionCamera();break;
                case "foot":Reframe(!closeUp);break;
                case "reset":Reframe(false,true);break;
                case "demo":BeginDemo();break;
                case "stop":EndDemo();break;
            }
            Report();
        }
    }
}
