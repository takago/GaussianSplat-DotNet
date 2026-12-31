Shader "GaussianSplat/Unity/AnisotropicURP"
{
    Properties
    {
        [NoScaleOffset] _SplatData ("Gaussian data", 2D) = "black" {}
        [NoScaleOffset] _NodePalette ("Node palette", 2D) = "black" {}
        _DataWidth ("Data texture width", Integer) = 1024
        _Radius ("Radius (sigma)", Range(1,3)) = 3
        _AlphaCutoff ("Alpha cutoff", Float) = 0.0039215686
        _Opacity ("Object opacity", Range(0,1)) = 1
        _ClipEnabled ("Clip enabled", Float) = 0
        _ClipPlane ("World clip plane", Vector) = (0,1,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Name "GaussianForward"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            Texture2D<float4> _SplatData;
            Texture2D<float4> _NodePalette;
            CBUFFER_START(UnityPerMaterial)
                int _DataWidth;
                float _Radius;
                float _AlphaCutoff;
                float _Opacity;
                float _ClipEnabled;
                float4 _ClipPlane;
            CBUFFER_END
            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 corner : TEXCOORD0;
                float2 address : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 gaussian : TEXCOORD0;
                float4 color : COLOR0;
                float planeDistance : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            float3 ToUnity(float3 p) { return float3(p.x,p.y,-p.z); }
            float4 ClipAxis(float3 axis, float4x4 node)
            {
                float3 local = ToUnity(mul(float4(axis,0),node).xyz);
                return mul(UNITY_MATRIX_VP,mul(UNITY_MATRIX_M,float4(local,0)));
            }
            float2 ProjectAxis(float4 d, float4 p)
            {
                return (d.xy - (p.xy/p.w)*d.w)/p.w;
            }
            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                o.planeDistance=1.0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = float4(2,2,2,1);
                int id = (int)v.address.x, row = (int)v.address.y;
                int x = (id * 4) % _DataWidth, y = (id * 4) / _DataWidth;
                float4 a = _SplatData.Load(int3(x,y,0));
                float4 b = _SplatData.Load(int3(x+1,y,0));
                float4 c = _SplatData.Load(int3(x+2,y,0));
                float4 rgba = _SplatData.Load(int3(x+3,y,0));
                rgba.a *= _Opacity;
                float4x4 node = float4x4(_NodePalette.Load(int3(0,row,0)),_NodePalette.Load(int3(1,row,0)),
                                        _NodePalette.Load(int3(2,row,0)),_NodePalette.Load(int3(3,row,0)));
                float3 center = ToUnity(mul(float4(a.w,b.w,c.w,1),node).xyz);
                float4 p = TransformObjectToHClip(center);
                if (!(p.w > 0.0001) || rgba.a < _AlphaCutoff) return o;
                float2 u = ProjectAxis(ClipAxis(a.xyz,node),p);
                float2 w = ProjectAxis(ClipAxis(b.xyz,node),p);
                float2 z = ProjectAxis(ClipAxis(c.xyz,node),p);
                // Same C = J A A^T J^T and Cholesky projection as the StereoKit shader.
                float3 jx = float3(u.x,w.x,z.x), jy = float3(u.y,w.y,z.y);
                float xx = dot(jx,jx), xy = dot(jx,jy), yy = dot(jy,jy);
                if (!(xx >= 0 && yy >= 0 && xx < 1e12 && yy < 1e12 && abs(xy) < 1e12)) return o;
                float radius = min(_Radius,sqrt(max(0.0,2.0*log(max(rgba.a/_AlphaCutoff,1.0)))));
                float2 extent = radius*sqrt(max(float2(xx,yy),float2(0,0)));
                if (any(abs(p.xy/p.w)-extent > 1.0)) return o;
                float l00 = sqrt(max(xx,1e-12));
                float l10 = xy/l00;
                float l11 = sqrt(max(yy-l10*l10,1e-12));
                o.gaussian = v.corner*radius;
                if (_ClipEnabled>0.5)
                {
                    float3 n=_ClipPlane.xyz;
                    float3 da=mul(UNITY_MATRIX_M,float4(ToUnity(mul(float4(a.xyz,0),node).xyz),0)).xyz;
                    float3 db=mul(UNITY_MATRIX_M,float4(ToUnity(mul(float4(b.xyz,0),node).xyz),0)).xyz;
                    float3 dc=mul(UNITY_MATRIX_M,float4(ToUnity(mul(float4(c.xyz,0),node).xyz),0)).xyz;
                    float3 d=float3(dot(da,n),dot(db,n),dot(dc,n));
                    float2 q=float2(dot(jx,d),dot(jy,d));
                    float k0=q.x/l00,k1=(q.y-l10*k0)/l11;
                    o.planeDistance=dot(TransformObjectToWorld(center),n)+_ClipPlane.w+dot(float2(k0,k1),o.gaussian);
                }
                p.xy += float2(l00*o.gaussian.x,l10*o.gaussian.x+l11*o.gaussian.y)*p.w;
                o.positionCS = p; o.color = rgba;
                return o;
            }
            float4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                clip(i.planeDistance);
                float r2 = dot(i.gaussian,i.gaussian);
                clip(_Radius*_Radius-r2);
                float alpha = min(.99,i.color.a*exp(-.5*r2));
                clip(alpha-_AlphaCutoff);
                return float4(i.color.rgb,alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
