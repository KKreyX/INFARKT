Shader "Infrakt/IrisCurrent"
{
 Properties {
  [PerRendererData] _MainTex ("Image",2D)="white"{}
  _Ash ("Resting",Float)=0
  _StencilComp ("Compare",Float)=8
  _Stencil ("Stencil",Float)=0
  _StencilOp ("Operation",Float)=0
  _StencilWriteMask ("Write",Float)=255
  _StencilReadMask ("Read",Float)=255
  _ColorMask ("Color",Float)=15
 }
 SubShader {
 Tags {"Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True"}
 Stencil {Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask]}
 Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
 Blend SrcAlpha OneMinusSrcAlpha
 ColorMask [_ColorMask]
 Pass {
 CGPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
 #include "UnityCG.cginc"
 #include "UnityUI.cginc"
 struct V {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float2 local:TEXCOORD1;fixed4 col:COLOR;};
 sampler2D _MainTex;
 float4 _ClipRect;
 float _Ash;
 V vert(appdata_full v){
   V o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.texcoord.xy;o.local=v.vertex.xy;o.col=v.color;return o;
 }
 fixed4 frag(V i):SV_Target {
   float2 uv=i.uv;
   if(_Ash<.5){
     float2 p=uv*2-1;
     float r=length(p);
     float a=atan2(p.y,p.x+.00001);
     float t=_Time.y;
     float pulse=sin(t*1.12)+.23*sin(t*2.24+.4);
     float flow=.018*sin(a*7+t*1.43-r*7)+.008*sin(a*19-t*1.7+r*10)+.003*sin(a*41+r*17-t*2);
     float2 d=float2(-p.y,p.x)*flow-p*(.126*pulse+.021*sin(a*9+r*11-t*1.5));
     uv+=.5*d*smoothstep(.22,.74,r)*(1-smoothstep(.78,1,max(abs(p.x),abs(p.y))));
   }
   fixed4 c=tex2D(_MainTex,uv)*i.col;
   if(_Ash>.5) c.rgb=dot(c.rgb,float3(.299,.587,.114))*.63+float3(.15,.16,.17);
   #ifdef UNITY_UI_CLIP_RECT
   c.a*=UnityGet2DClipping(i.local,_ClipRect);
   #endif
   return c;
 }
 ENDCG
 }
 }
}
