Shader "Filament/Double Knit"
{
    Properties
    {
        _Dye ("Dye", Vector) = (.063,.049,.079,1)
        _Gloss ("Lustre", Range(0,1)) = .68
        _Den ("Denier", Range(10,100)) = 34
        _Mode ("Pattern", Float) = 0
        [HideInInspector] _Kind ("Surface", Float) = 0
        [HideInInspector] _Side ("Normal sign", Float) = 1
        [HideInInspector] _CullMode ("Cull", Float) = 2
        [HideInInspector] _WriteDepth ("Depth", Float) = 0
        [HideInInspector] _Leg ("Side", Float) = 1
        [HideInInspector] _Stance ("Pose", Float) = 0
        [HideInInspector] _RunCount ("Run count", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        Pass
        {
            Name "StudioForward"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull [_CullMode]
            ZWrite [_WriteDepth]
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _Dye;
            float4 _Wounds[16]; // Membrane.MaxRuns
            float _RunCount;
            float _Gloss, _Den, _Mode, _Kind, _Side, _Leg, _Stance;
            float3 _Lens;
            float4 _Rig[12], _Hem;
            CBUFFER_END
            struct appdata {
                float4 vertex:POSITION;
                float3 normal:NORMAL;
                float2 uv:TEXCOORD0;
                float2 stretch:TEXCOORD1;
                float3 rest:TEXCOORD2;
            };
            struct v2f {
                float4 pos:SV_POSITION;
                float3 norm:TEXCOORD0;
                float3 data:TEXCOORD1;
                float3 world:TEXCOORD2;
                float3 rest:TEXCOORD3;
            };
float3 framePoint(int k,float4 p) {
    return float3(dot(_Rig[k],p),dot(_Rig[k+1],p),dot(_Rig[k+2],p));
}
float3 skinPose(float4 p,float3 rest) {
    // Integrated joint curve, shared with Membrane.Project.
    float radius=.009+.039*smoothstep(.001,.035,rest.y);
    float t=clamp((rest.z-.141)/radius,-1.,1.);
    float foot=.5-t*(.75-.25*t*t);
    float arc=.1875*radius*(1.-t*t)*(1.-t*t)*p.w;
    float ankle=smoothstep(.055,.130,rest.y);
    float width=.224-.072*smoothstep(-.021,.061,rest.z);
    float knee=smoothstep(-.5,.5,(rest.y-.494)/width);
    float3 v=lerp(framePoint(0,p),framePoint(3,p),foot);
    v+=arc*float3(_Rig[0].z-_Rig[3].z,_Rig[1].z-_Rig[4].z,_Rig[2].z-_Rig[5].z);
    v=lerp(v,framePoint(6,p),ankle);
    v=lerp(v,framePoint(9,p),knee);
    if(rest.y>.38 && rest.y<.61 && p.w>0.0){
        // Pose-space corrective at the front of the knee, in metres.
        float3 sy=float3(_Rig[6].y,_Rig[7].y,_Rig[8].y);
        float3 ty=float3(_Rig[9].y,_Rig[10].y,_Rig[11].y);
        float3 axis=framePoint(6,float4(0,0,1,0))+framePoint(9,float4(0,0,1,0));
        float bend=max(0.0,1.0-dot(sy,ty));
        float h=(rest.y-.489)/.055,w=(rest.x+.004)/.025;
        float hBack=(rest.y-.496)/.077;
        float fold=(1.0-smoothstep(-.032,.032,rest.z))*.018*exp(-hBack*hBack);
        float cap=smoothstep(.002,.063,rest.z)*(.015+.0075*exp(-w*w))*exp(-h*h);
        float hi=(rest.y-.508)/.024,lo=(rest.y-.478)/.017,depth=(rest.z-.026)/.034;
        float relief=.0031*exp(-hi*hi)-.0024*exp(-lo*lo);
        float3 sideAxis=framePoint(6,float4(1,0,0,0))+framePoint(9,float4(1,0,0,0));
        float lateral=(rest.x+.004)/.048*relief*exp(-depth*depth);
        v+=bend*4.0*knee*(1.0-knee)*(normalize(axis)*(cap-fold)+sideAxis*(.5*lateral));
    }
    return v;
}
float3 displace(float3 pos,float3 rest,float leg,float stance) {
    if(abs(leg)<.5) {
        float h=1.0-smoothstep(.685,.989,rest.y);
        float x=pos.x;
        // Keep the pleats continuous beyond the top crop on tall screens.
        float top=max(0.0,rest.y-.923);
        pos.y+=top*top*102.0;
        pos.x+=_Hem.x*(1.0+.16*h);
        pos.y+=x*_Hem.z+.003*sin(stance*5.1+12.0*x)*h+_Hem.y;
        pos.z+=_Hem.w*(.43+.57*h)+.008*sin(21.0*x+stance*3.3)*h;
        return pos;
    }
    return skinPose(float4(pos,1.0),rest);
}
float3 deformNormal(float3 n,float3 rest,float leg,float stance) {
    if(abs(leg)<.5)return normalize(float3(n.x-n.y*_Hem.z,n.y,n.z));
    if((rest.y>.381 && rest.y<.607) || rest.y<.132){
        // Rebuild the normal from two deformed tangents, including the fold
        // on the back. One of the legs is reflected by the rig.
        float3 t=normalize(cross(n,abs(n.x)<.89?float3(1,0,0):float3(0,1,0)))*.00035;
        float3 b=cross(n,t);
        float3 vt=skinPose(float4(rest+t,1),rest+t)-skinPose(float4(rest-t,1),rest-t);
        float3 vb=skinPose(float4(rest+b,1),rest+b)-skinPose(float4(rest-b,1),rest-b);
        float3 nn=cross(vt,vb)*leg;
        if(dot(nn,nn)>1e-18)return normalize(nn);
    }
    return normalize(skinPose(float4(n,0.0),rest));
}

            v2f vert(appdata v) {
                v2f o;
                o.world=displace(v.vertex.xyz,v.rest,_Leg,_Stance);
                o.pos=TransformObjectToHClip(o.world*float3(1,1,-1));
                o.norm=deformNormal(v.normal,v.rest,_Leg,_Stance);
                o.data=float3(v.uv,v.stretch.x);
                o.rest=v.rest;
                return o;
            }
float sat(float x){return clamp(x,0.0,1.0);}
float band(float x,float center,float width,float blur) {
    return 1.0-smoothstep(width-blur,width+blur,abs(x-center));
}
float hsh(float2 p) {
    float3 k=frac(float3(p.x,p.y,p.x)*float3(.1031,.1030,.0973));
    k+=dot(k,k.yzx+33.33);
    return frac((k.x+k.y)*k.z);
}
float clothNoise(float2 p) {
    float2 i=floor(p),u=frac(p);u=u*u*(3.0-2.0*u);
    return lerp(lerp(hsh(i),hsh(i+float2(1,0)),u.x),lerp(hsh(i+float2(0,1)),hsh(i+float2(1,1)),u.x),u.y);
}
float4 shade(float3 world, float3 rest, float3 normalWS,float3 view,float2 uv,float strain,float3 dye,float den,float mode,float kind,float side,float leg,float2 pixel) {
    float3 n=normalize(normalWS)*side;
    float nv=sat(dot(n,view));
    float edge=1.0-nv;
    float3 key=normalize(float3(-.72,.57,.93));
    float3 key2=normalize(float3(.58,.08,.85));
    float3 rim=normalize(float3(.85,.25,-.52));
    float3 H1=normalize(key+view);
    float3 H2=normalize(key2+view);
    float3 H3=normalize(rim+view);
    float diff=sat(.43+.57*dot(n,key));
    float fill=sat(.51+.49*dot(n,key2));
    float blue=sat(dot(n,rim));
    float fres=pow(edge,3.3);
    float strip=pow(sat(dot(n,H1)),19.0);
    float hot=pow(sat(dot(n,H1)),62.0);
    float bounce=pow(sat(dot(n,H2)),34.0);
    float kick=pow(sat(dot(n,H3)),21.0);
    float v=uv.y;
    float grain=hsh(pixel)-.5;
    float3 cool=float3(.59,.75,1.0);
    float3 warm=float3(1.0,.856,.81);
    float3 color=float3(0,0,0);
    float alpha=1.0;
    float floorAO=.60+.40*smoothstep(.0,.044,world.y);
    float shadeY=1.0-.72*smoothstep(.588,.76,world.y);
    float inner=1.0-.38*(1.0-smoothstep(.0,.105,abs(world.x)))*sat(leg*-n.x+.2);
    float ambient=inner*floorAO*shadeY;
    if(kind>1.5) {
        float trim=band(v,.927,.006,.002)+band(v,.961,.0035,.0016);
        float satin=band(v,.944,.038,.002);
        float shine=.048*diff+.074*fill+.22*strip+.145*kick+.10*fres+.12*blue;
        color=float3(.084,.082,.102)*(.57+diff)+float3(.85,.85,1)*shine*(.38+.37*satin);
        color+=float3(.037,.031,.043)*sin(v*1950.0)*.16;
        color=lerp(color,float3(.824,.677,.454)*(.33+shine*2.33+.4*diff),trim);
        color*=.80+.20*smoothstep(.0,.08,world.y-.7);
        return float4(color+grain*.022,1.0);
    }
    if(kind>.5) {
        // Soft key, warm diffuse wrap and low frequency chromatic variation.
        float2 dermis=rest.xy+rest.zy*float2(.67,.24)+leg*.19;
        float mottling=clothNoise(dermis*36.0)-.5;
        float fine=clothNoise(dermis*164.0)-.5;
        float blush=.7*band(rest.y,.497,.035,.052)+.75*band(rest.y,.078,.026,.039)
            +smoothstep(.121,.188,rest.z)*(1.0-smoothstep(.02,.09,rest.y));
        float3 albedo=float3(.987,.794,.694)+float3(.019,-.073,-.047)*blush;
        albedo+=float3(.022,.043,.027)*mottling+fine*.021;
        float3 tint=lerp(float3(.34,.25,.297),float3(.99,.959,.945),smoothstep(.01,1.14,diff));
        color=albedo*tint+float3(.121,.108,.122)*fill+cool*(.136*blue+.092*kick+.060*fres);
        color+=warm*(.029*strip+.028*hot+.052*bounce);
        // Nail bed, narrow free edge and fine folds under the translucent toe.
        // Normalized local ellipses are aligned with each distal phalanx.
        if(rest.z>.119 && rest.y<.042 && rest.y>.009) {
            float3 p=rest*1000.;
            float4 box=p.x < -10.5 ? float4(-20.0,183.7,7.21,6.24):
                       p.x < 7.5 ? float4(.1,176.8,4.90,5.14):
                       p.x < 21.3 ? float4(14.3,170.5,4.60,4.49):
                       p.x < 34.9 ? float4(27.4,161.1,4.30,4.04):
                       float4(40.8,147.7,3.22,3.18);
            float2 local=(p.xz-box.xy)/box.zw;
            local.x+=clamp(box.x*.005,-.10,.15)*local.y;
            local.y+=.112*local.x*local.x;
            float2 a=abs(local);
            float d=dot(a*a,a);
            float aa=clamp(fwidth(d),.055,.76);
            float cover=smoothstep(10.2,15.,p.y);
            float nail=(1.-smoothstep(.89-aa,1.03+aa,d))*cover;
            float rimLine=band(d,1.12,.08,aa+.095)*cover;
            float ridge=band(local.y,-1.68-.135*local.x*local.x,.056,.14)*sat(1.-a.x*.66)*cover;
            float edgeLight=smoothstep(.56,.89,local.y);
            color=lerp(color,color*float3(1.018,.913,.959)+float3(.028,.012,.015),nail);
            color+=nail*(.041+.058*edgeLight+.075*hot+.020*cos(local.x*3.14))*float3(1.,.86,.78);
            color*=1.-.046*rimLine-.04*ridge;
        }
        float forefoot=smoothstep(.110,.156,rest.z+.31*rest.x)*(1.-smoothstep(.032,.065,rest.y));
        float ao=pow(sat(uv.x),lerp(1.76,1.05,forefoot));
        // A little diffuse bounce from the neighbouring surfaces reduces
        // harsh dark intervals where the toes meet under the knit.
        float3 wrap=albedo*float3(.80,.74,.75)+float3(.06,.054,.064)*fill;
        color=lerp(color,wrap,forefoot*(.26+.10*(1.-ao)));
        // Contact darkening under the detached fabric, and between the toes.
        float sep=smoothstep(.0002,.005,strain)*(1.0-.68*smoothstep(.009,.076,strain));
        color*=lerp(float3(.37,.235,.21)+forefoot*float3(.124,.138,.154),float3(1,1,1),ao)*ambient;
        color*=1.0-float3(.13,.16,.18)*sep;
        return float4(color+grain*.018,1.0);
    }
    // The two tangent directions follow the knit in the current deformation.
    // Solve for dP/dv up to scale so the UV seam and a mirrored leg agree.
    float3 px=ddx(world),py=ddy(world);
    float3 along=py*ddx(uv.x)-px*ddy(uv.x);
    along-=dot(n,along)*n;
    float3 fallback=float3(.015,1.0-smoothstep(.71,.842,v),-smoothstep(.72,.837,v));
    if(dot(along,along)<1.0e-21)along=fallback-dot(fallback,n)*n;
    float3 warp=along*rsqrt(max(1e-24,dot(along,along)));
    float3 course=cross(n,warp);
    float dorsal=smoothstep(.045,.129,rest.z)*(1.0-smoothstep(.056,.102,rest.y));
    float ankle=1.0-smoothstep(.102,.158,rest.y);
    float instep=ankle*smoothstep(.012,.062,rest.z);
    float toePad=smoothstep(.118,.171,rest.z+.27*rest.x)*ankle;
    // The stronger toe yarn starts in a shallow arc across the metatarsals.
    float toeLine=rest.z+.30*rest.x+.00225*sin(55.*rest.x+.25)-.151;
    float toe=dorsal*smoothstep(-.0018,.0018,toeLine);
    float joinWidth=clamp(fwidth(toeLine)*.6,.00011,.0015);
    float cap=dorsal*band(toeLine,0.0,.00055,joinWidth);
    float flatlock=dorsal*band(toeLine,.00165,.00024,joinWidth);
    float heel=1.0-smoothstep(.80,1.0,length(float2((rest.z+.04)/.060,rest.y/.055)));
    float seam=(1.0-smoothstep(.70,.84,v))*band(min(uv.x,1.0-uv.x),0.0,.0015,.0015);
    // A pair of curved thread legs per stitch. Integrate to their average
    // coverage as soon as the loop drops below a pixel.
    float2 grid=float2(uv.x*249.0,v*727.0);
    float2 cell=grid+float2(.035*sin(grid.y*1.63),.11*cos(grid.x*3.14159));
    float2 delta=fwidth(grid);
    float res=max(delta.x,delta.y);
    float vis=1.0-smoothstep(.29,1.0,res);
    float2 st=frac(cell)-.5;
    float theta=6.283185*(st.x+.32*cos(st.y*6.283185));
    float rib=cos(theta);
    float legs=cos(6.283185*(abs(st.x)*1.24-abs(st.y+.09)*.68));
    float loops=.57*legs+.28*rib+.15*cos(st.y*6.283185);
    float detail=vis*(loops-.035)*(.073+.015*instep+.005*toe);
    float capStitches=.5+.5*cos(6.283185*(rest.x*766.+toeLine*271.))*(1.-smoothstep(.2,.87,fwidth(rest.x)*766.));
    float d=dot(dye,float3(.26,.63,.11));
    float trans=1.0/(1.0+max(0.0,strain)*1.02);
    float density=clamp(.188+.00665*den+.083*d+(.149-.038*d)*toe+.049*heel,.05,.93);
    alpha=1.0-pow(max(.001,1.0-density),trans/max(.204,lerp(nv,sqrt(.70*nv*nv+.30),.67*toePad)));
    alpha=sat(alpha+detail+.20*max(0.0,-strain)+(.086+.038*capStitches)*cap+.052*flatlock+.123*seam);

    // Softbox reflections have a narrow core across the thread, a longer
    // falloff along it and a second, cooler lobe at grazing incidence.
    float3 studioH=normalize(view+float3(-.708,.275,.650));
    float3 edgeH=normalize(view+float3(.923,.291,-.155));
    float gl=saturate(_Gloss);
    float width=lerp(16.,46.,gl)*(1.-.29*instep);
    float across=dot(course,studioH);
    float parallelH=dot(warp,studioH);
    float beam=sat(dot(n,studioH))*exp2(-width*across*across-6.2*parallelH*parallelH);
    float silk=beam*exp2(-70.*across*across-1.6*parallelH*parallelH);
    float3 topH=normalize(view+float3(-.18,.855,-.485));
    float weft=dot(course,topH),alongTop=dot(warp,topH);
    float dorsalLight=sat(dot(n,topH))*exp2(-12.4*weft*weft-5.1*alongTop*alongTop);
    float rimU=dot(course,edgeH),rimV=dot(warp,edgeH);
    float cold=sat(dot(n,edgeH))*exp2(-34.*rimU*rimU-5.3*rimV*rimV);
    float stress=smoothstep(.015,.55,strain);
    float grainUV=clothNoise(float2(uv.x*97.,v*92.))-.50;
    float fuzz=(hsh(floor(float2(uv.x*549.,v*1101.)))-.5)*(1.-smoothstep(.34,1.05,res));
    float silken=(.279*beam+.125*silk+.155*strip+.052*hot+.312*dorsalLight*ankle);
    // A progressive upper range preserves soft mids and adds a bright,
    // concentrated glint at the very top of the slider.
    float glossGain=.094+1.13*gl+.614*gl*gl*gl;
    float sheen=glossGain*(.93-.408*toePad-.16*heel)*(.92+.15*stress+.09*grainUV+.19*fuzz+.14*vis*loops);
    float3 tint=lerp(warm,cool,sat(blue+fres*.76));
    float3 lights=float3(1.,.921,.86)*silken+float3(.754,.812,1.)*((.243*cold+.084*kick+.089*bounce)*(1.-.34*instep)+.106*fres);
    color=dye*(.45+.60*diff+.13*fill)+tint*(.013+.023*diff+.091*fres+.088*blue);
    color+=lights*sheen*(1.-.64*d);
    // Broad fill from the fabric over the ball and toes softens the silhouette.
    color+=instep*(.011+.016*diff)*float3(1.,.88,.845)*(1.-d);
    color+=detail*.61+.017*grain+.008*grainUV;
    color*=1.0-(.114-.109*d)*toe-.089*heel-(.117-.079*d)*cap-.18*seam;
    color+=warm*((.073+.059*diff)*(1.-d)*toe+.049*flatlock+.045*cap*capStitches);
    color+=stress*(.019+.12*silken+.063*kick)*lerp(tint,dye,.36);
    alpha+=stress*.033;
    float crease=rest.y+.002*sin(39.0*uv.x+rest.y*64.0)+.0023*sin(18.8*uv.x+1.8);
    float bunch=band(rest.y,.099,.010,.027)*(.44+.34*cos(uv.x*12.56637))*exp(-max(0.0,strain)*18.0);
    float pleat=sin(crease*662.0+1.46*sin(139.0*crease));
    color+=bunch*.022*pleat;alpha=clamp(alpha-bunch*.019*pleat,0.0,1.0);
    // Fine compression folds fade when the leg straightens or cloth lifts.
    float bend=sat(1.0-(_Rig[6].y*_Rig[9].y+_Rig[7].y*_Rig[10].y+_Rig[8].y*_Rig[11].y));
    float foldAt=rest.y-.493-.065*rest.x-.006*sin(rest.x*52.0+rest.z*16.0);
    float crumple=bend*(1.0-smoothstep(-.021,.022,rest.z))*exp(-max(0.0,strain)*12.0);
    float pleatA=band(foldAt,0.0,.005,.005)+.48*band(foldAt,-.017,.004,.005);
    float pleatB=band(foldAt,.007,.004,.004)+.45*band(foldAt,-.010,.004,.005);
    color+=crumple*(.047*pleatB-.021*pleatA);
    alpha+=crumple*(.085*pleatA-.028*pleatB);
    color*=pow(saturate(ambient),.73);
    if(side<0.0){color*=.81;alpha*=.84;}
    float2 diag=float2(uv.x*19.0+v*27.0,uv.x*19.0-v*27.0);
    float2 dd=abs(frac(diag+.5)-.5),w=fwidth(diag);
    float lace=1.0-min(smoothstep(.011-w.x*.32,.037+w.x*.32,dd.x),smoothstep(.011-w.y*.32,.037+w.y*.32,dd.y));
    if(mode>.5 && mode<1.5) {
        float motif=(1.0-smoothstep(.03,.102,length(dd)))*.94;
        float printMask=max(lace*.64,motif)*(1.0-toe);
        alpha=lerp(alpha,.986,printMask);color=lerp(color,color*.51+warm*.023,printMask);
    }
    if(mode>1.5) {
        float3 base=lerp(float3(.12,.18,.31),float3(.24,.81,.74),smoothstep(.0,.42,strain));
        base=lerp(base,float3(1.0,.36,.19),smoothstep(.25,1.9,strain));
        color=base*(.64+.44*diff)+lace*.116+fres*.20;
        alpha=.98;
    }
    // A run is a group of dropped wales. Distances are measured in stitches,
    // not world or screen space. Surviving weft threads remain attached to
    // the knit even while the surface is being stretched.
    // Compute derivatives before branching on the local stitch footprint.
    float aaRun=clamp(.49*max(delta.x,delta.y),.064,1.15);
    float initialAlpha=alpha;
    float3 cloth=color;
    float strongest=0.0;
    [loop] for(int site=0;site<(int)_RunCount;site++) {
        float4 wound=_Wounds[site];
        float2 r=float2(frac(uv.x-wound.x+.5)-.5,v-wound.y)*float2(249.0,727.0);
        float amount=wound.z;
        // Include all dropped stitches, even beyond the visible opening.
        if(abs(r.x)>43.0 || abs(r.y)>4.0+107.0*(.20+.80*amount))continue;
        float aa=aaRun;
        float seed=frac(wound.x*12.83+wound.y*3.87+leg*.57)*49.0;
        float tilt=wound.w;
        float pull=smoothstep(.04,1.75,strain);
        float openWidth=(.39+.61*smoothstep(.04,.93,amount))*(.43+.57*amount);
        float reach=(.26+.74*amount)*smoothstep(.0,.19,amount);
        float y=r.y;
        float x=r.x-tilt*clamp(y,-18.0*reach,20.0*reach)
            -.68*sin(y*.119+seed)-.24*sin(y*.32+.5*seed);
        float yy=y+(x*.28)*tilt;
        // Long thin runs split off from the main tear. Each channel has its
        // own stopping course, tight sides and an irregular row of surviving loops.
        float ladder=0.0;
        float gather=0.0;
        float spine=0.0;
        float track=0.0;
        float zx=r.x-.31*sin(y*.104+seed);
        for(int j=0;j<7;j++){
            float lane=float(j)-3.0;
            float a=hsh(float2(seed+lane,2.05));
            float b=hsh(float2(6.21,seed+lane));
            float extent=(.20+.80*amount)*smoothstep(.0,.13,amount);
            float north=(19.0+31.0*a+28.0*(1.0-abs(lane)/3.0))*extent;
            float south=(16.0+24.0*b+17.0*(1.0-abs(lane)/3.0))*extent;
            if(j==2)north+=35.0*extent;
            if(j==4)south+=29.0*extent;
            float endFade=smoothstep(-2.1,.7,min(north+y,south-y));
            float uneven=.5+.5*sin(lane*9.7+seed);
            float at=lane*(2.3+.78*amount)+(.39+.8*a)*sin(lane*5.7+seed);
            float width=(.21+1.14*b*b+.64*(1.0-abs(lane)/3.0))*smoothstep(.0,.25,amount);
            float sideDist=abs(zx-at-tilt*clamp(y,-13.0*reach,13.0*reach)
                -.16*sin(y*.28+lane*1.64)-.26*sin(y*.105+seed+lane*.33));
            float tip=min(north+y,south-y);
            float loose=.5+.5*sin(y*.167+lane*12.2+.92*sin(y*.33+.55*seed));
            width*=(.21+.79*smoothstep(.0,10.0,tip))*(.77+.28*loose);
            float pause=smoothstep(.0,.31,loose+uneven*.32-.12);
            endFade*=.35+.65*pause;
            float snip=1.0-smoothstep(width-aa,width+aa,sideDist);
            float edgeDist=abs(sideDist-width);
            float border=(1.0-smoothstep(.12,.34+aa,edgeDist))*.16/(aa+.29);
            float intact=(.84+.13*cos(y*.43+lane))*(.62+.38*b);
            float mask=endFade*smoothstep(.0,.18,amount)*(.33+.67*uneven);
            ladder=max(ladder,mask*snip*intact);
            gather=max(gather,border*mask);
            spine=max(spine,mask*(1.0-smoothstep(.0,.33+aa,sideDist-width))*(1.0-smoothstep(.0,1.8,abs(tip))));
            track=max(track,snip*mask*(.5+.5*a));
        }
        
        float bite=clothNoise(float2(yy*.26+seed,2.47))-.5;
        float serration=clothNoise(float2(yy*.88+seed,round(x*.74)))-.5;
        // Overlapping ends of released columns retract by different amounts.
        float t=yy/max(1.0,(yy<0.0?23.0:17.0)*reach);
        float taper=clamp(1.0-abs(t),0.0,1.0);
        float breadth=12.6*openWidth*(.70+.30*smoothstep(.16,.8,amount))*(1.0+.12*pull);
        float w0=breadth*(.76+.16*sin(.29*yy+seed)+.081*sin(.57*yy+.39*seed)+.24*bite);
        float neck=pow(taper,.69)*w0;
        float curl=1.21*sin(.304*yy+seed*3.02)+.78*sin(.525*yy+seed*.61);
        float split=abs(x+.107*yy+1.13*bite+curl*openWidth)-neck;
        float fray=clothNoise(float2(floor(x+.5)+seed,5.78))-.51;
        float rip=max(split,max(-yy-23.0*reach,yy-17.0*reach))+.93*serration+1.52*fray;
        float split2=max(abs(x+5.13*openWidth+.116*yy)-(3.41+1.3*bite)*openWidth,
            abs(yy+6.13*reach+.25*x)-11.0*reach)+serration+fray;
        rip=min(rip,split2);
        float gap=(1.0-smoothstep(-aa,aa,rip))*smoothstep(.045,.39,amount);
        // Loose ends curl back towards the dense stitch rows. Only some of
        // the courses still span the opening, with droop between anchor points.
        float mid=clamp(x/max(1.1,neck),-1.0,1.0);
        float span=1.0-mid*mid;
        float meander=sin(.28*x+yy*.45+seed);
        float row=yy+span*(.69+1.07*sin(.21*yy+seed)+.41*meander)
           +.20*sin(x*.49+yy*.38)+.095*mid*yy+.51*mid*cos(yy*.37+seed);
        float course=floor(row+.5);
        float pick=hsh(float2(course+seed,6.11));
        float pick2=hsh(float2(course+seed,3.71));
        float pick3=hsh(float2(course+seed,2.21));
        float keep=step(.79-.25*smoothstep(.4,1.0,abs(t)),pick);
        float endPos=.38+4.08*pick3+mid*(pick-.63)*2.6;
        float tail=smoothstep(-endPos-.45,-endPos+.62,rip)*step(.31,pick2);
        float frizz=(1.0-keep)*smoothstep(.0,2.5,-rip);
        float looseEnd=frizz*(.31*sin(x*1.18+pick3*15.0)+.17*cos(2.32*x+seed));
        float threadDistance=abs(row-course+.105*sin(.67*x+6.0*pick)+looseEnd);
        float strand=(1.0-smoothstep(.023,.14+min(.35,aa*.69),threadDistance))*.24/(.21+aa*.51);
        float links=strand*max(keep,tail)*(.39+.45*pick2)*smoothstep(.0,.30,amount);
        // Fine, much shorter ends remain attached to the torn selvedge.
        float flyaway=abs(frac(yy*1.72+.34*sin(x*1.94+yy*.47)+.12*sin(yy*1.28+.82*x))-.5);
        float fluff=(1.0-smoothstep(.03,.10+aa*.33,flyaway))*smoothstep(-2.25,-.05,rip)
            *(.08+.37*pick3)/(1.0+aa*1.3);
        float rung=abs(frac(y+.13*sin(x*.73)+.5)-.5);
        float loopsLeft=(1.0-smoothstep(.04,.20+aa*.54,rung))*.22/(aa*.58+.22);
        float rib=(1.0-smoothstep(.035,.175+.48*aa,abs(frac(x+.27)-.5)))*.18/(.15+aa);
        float tufts=clothNoise(float2(yy*.41+seed,x*.98));
        float border=(1.0-smoothstep(.14,.63+aa,abs(rip-.21)))*(.31+.61*tufts)*smoothstep(.06,.33,amount);
        float rimFold=(1.0-smoothstep(.0,2.6+aa,abs(rip-.91)))*smoothstep(.06,.37,amount);
        float tension=clamp(.46*gather+.40*spine+.45*border+.26*rimFold,0.0,1.0);
        float intactAlpha=initialAlpha*(1.0-ladder*(.85-.41*loopsLeft));
        intactAlpha+=.18*track*loopsLeft+.15*track*rib+.52*tension;
        float fuzz=max(links,fluff+.37*border);
        // Merge transparencies before shading. A crossing ladder must never
        // fill an existing opening or double the opacity of the rolled lip.
        float localAlpha=lerp(intactAlpha,fuzz,gap);
        alpha=(localAlpha<initialAlpha || alpha<initialAlpha)
            ? min(alpha,localAlpha) : max(alpha,localAlpha);
        float effect=gap*2.0+max(tension,ladder);
        if(effect<=strongest)continue;
        strongest=effect;
        float3 yarn=dye*(.59+.45*diff+.48*d)+warm*(.020+.118*silken+.048*tufts);
        color=lerp(cloth,yarn,clamp(tension*.81+gap+.22*ladder,0.0,1.0));
        color+=tint*(.063*gather*tufts+.094*gap*links*(.75+.70*meander));
        color*=(1.0-(.19*rimFold+.12*spine)*(1.0-d));
    }
    return float4(color,clamp(alpha,0.0,.997));
}

            float4 frag(v2f i):SV_Target {
                float4 col=shade(i.world,i.rest,i.norm,_Lens,i.data.xy,i.data.z,_Dye.rgb,_Den,_Mode,_Kind,_Side,_Leg,i.pos.xy);
                #ifndef UNITY_COLORSPACE_GAMMA
                col.rgb=SRGBToLinear(max(.0,col.rgb));
                #endif
                return col;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
