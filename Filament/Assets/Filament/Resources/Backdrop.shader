Shader "Filament/Studio Backdrop" {
    SubShader {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Background" "RenderType"="Opaque" "DisableBatching"="True" }
        Pass
        {
            Name "StudioForward"
            Tags { "LightMode"="SRPDefaultUnlit" }
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float3 _AxisR, _AxisU, _Lens, _Pivot;
            float _Stance;
            float4 _FootL,_FootR;
            CBUFFER_END
            struct v2f { float4 pos:SV_POSITION; float2 p:TEXCOORD0; };
            v2f vert(float4 v:POSITION) {
                v2f o; o.pos=TransformObjectToHClip(v.xyz);o.p=v.xy;return o;
            }
float hashG(float2 x){float3 k=frac(float3(x.x,x.y,x.y)*float3(.1031,.1030,.0973));k+=dot(k,k.yzx+33.33);return frac((k.x+k.y)*k.z);}
float noiseG(float2 x){
    float2 i=floor(x),f=frac(x);f=f*f*(3.0-2.0*f);
    return lerp(lerp(hashG(i),hashG(i+float2(1,0)),f.x),lerp(hashG(i+float2(0,1)),hashG(i+1.0),f.x),f.y);
}
float shadow(float2 pt,float leg,float stance){
    float4 contact=leg<0.0?_FootL:_FootR;
    float2 d=pt-contact.xy;
    float sn=contact.z;
    float co=sqrt(1.0-sn*sn);
    d=float2((co*d.x-sn*d.y)*leg,co*d.y+sn*d.x);
    float2 u=float2((d.x-.008)/.047,(d.y+.006)/.062);
    float2 h=float2((d.x-.002)/.033,(d.y+.151)/.061);
    float2 broad=float2((d.x-.022*leg)/.077,(d.y+.094)/.175);
    float press=exp(-4.9*max(.0,contact.w));
    float toe=1.0-smoothstep(.0,.24,-contact.w);
    float lifted=smoothstep(.75,1.5,contact.w);
    float result=(1.0-.90*toe*exp(-dot(u,u)*1.08))*(1.0-.89*press*exp(-dot(h,h)*.92))*(1.0-.55*exp(-dot(broad,broad)));
    float2 soft=float2((d.x*leg+d.y*.46+.033)/.155,(d.y+.37)/.52);
    return lerp(result,1.0,lifted)*(1.0-(.57-.34*lifted)*exp(-dot(soft,soft)));
}
float3 studio(float3 ray,float3 view,float2 xy,float2 pixel,float stance){
    float2 p=xy-float2(.2,.07);
    float vign=exp(-dot(p,p)*.86);
    float glow=exp(-dot(p-float2(.25,.3),p-float2(.25,.3))*2.05);
    float3 bg=float3(.048,.047,.062)+float3(.095,.087,.117)*vign+float3(.10,.119,.16)*glow;
    float t=ray.y/max(.08,view.y);
    float2 pos=ray.xz-view.xz*t;
    float d2=dot(pos,pos);
    float3 light=lerp(float3(.26,.228,.235),float3(.193,.225,.294),smoothstep(-.44,.46,pos.x));
    float n=noiseG(pos*36.0)*.033+noiseG(pos*142.0)*.033+noiseG(pos*458.0)*.039;
    float3 floorColor=(light*(1.0+.76*exp(-3.0*d2))+n-.045)*(.35+.65*exp(-1.43*d2));
    floorColor*=shadow(pos,1.0,stance)*shadow(pos,-1.0,stance);
    float f=(1.0-smoothstep(.12,1.12,t))*(1.0-smoothstep(.68,2.0,d2));
    return lerp(bg,floorColor,f)+.023*(hashG(pixel)-.5);
}

            float4 frag(v2f i):SV_Target {
                float3 ray=_Pivot+i.p.x*_AxisR+i.p.y*_AxisU;
                float3 c=studio(ray,_Lens,i.p,i.pos.xy,_Stance);
                #ifndef UNITY_COLORSPACE_GAMMA
                c=SRGBToLinear(c);
                #endif
                return float4(c,1);
            }
            ENDHLSL
        }
    }
}
