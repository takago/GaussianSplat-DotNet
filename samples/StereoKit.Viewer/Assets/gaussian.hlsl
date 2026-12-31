#include "stereokit.hlsli"
//--name = GaussianSplat/Anisotropic
//--splat_data = white
//--node_palette = white
//--splat_radius = 3.0
//--splat_alpha_cutoff = 0.00392156862745
//--splat_tight_bounds = 0.0
//--splat_static_path = 0.0
//--splat_project_fast = 0.0
//--splat_texel = 0.0009765625
//--splat_pixel_x = 0.0015625
//--splat_pixel_y = 0.0025
//--splat_variance = 0.0
//--splat_max_sigma_px = 0.0
//--splat_oversize_mode = 0.0
//--splat_center_margin = 0.0
//--splat_near_sigma = 0.0
//--splat_min_opacity = 0.0
//--splat_scale = 1.0
//--splat_opacity = 1.0
//--splat_clip_enabled = 0.0
//--splat_clip_x = 0.0
//--splat_clip_y = 1.0
//--splat_clip_z = 0.0
//--splat_clip_d = 0.0
float splat_texel;
float splat_pixel_x;
float splat_pixel_y;
float splat_variance;
float splat_max_sigma_px;
float splat_oversize_mode;
float splat_center_margin;
float splat_near_sigma;
float splat_min_opacity;
float splat_scale;
float splat_radius;
float splat_alpha_cutoff;
float splat_tight_bounds;
float splat_static_path;
float splat_project_fast;
float splat_opacity;
float splat_clip_enabled;
float splat_clip_x;
float splat_clip_y;
float splat_clip_z;
float splat_clip_d;
Texture2D splat_data : register(t0);
SamplerState splat_data_s : register(s0);
Texture2D node_palette : register(t1);
SamplerState node_palette_s : register(s1);

struct VertexIn {
    float4 position : SV_POSITION;
    float3 address : NORMAL0;
    float2 gaussian : TEXCOORD0;
    float4 color : COLOR0;
};
struct VertexOut {
    float4 position : SV_POSITION;
    float2 gaussian : TEXCOORD0;
    float4 color : COLOR0;
    float plane_distance : TEXCOORD1;
    uint view_id : SV_RenderTargetArrayIndex;
};

// Derivative of the homogeneous perspective divide, evaluated at the center.
float2 projectAxis(float3 axis, float4 centerClip, float4x4 world, float4x4 viewProjection) {
    float4 d = mul(mul(float4(axis,0),world),viewProjection);
    return (d.xy - (centerClip.xy/centerClip.w)*d.w)/centerClip.w;
}

VertexOut vs(VertexIn input, uint instance : SV_InstanceID) {
    VertexOut o;
    o.plane_distance=1.0;
    o.view_id = instance % sk_view_count;
    uint id = instance / sk_view_count;
    // Static SPLAT/PLY models use an identity node palette. The experimental
    // uniform avoids four texture reads and a matrix multiply per vertex.
    float4x4 world = sk_inst[id].world;
    if (splat_static_path < 0.5) {
        float row=input.address.z;
        float4 r0=node_palette.SampleLevel(node_palette_s,float2(.125,row),0);
        float4 r1=node_palette.SampleLevel(node_palette_s,float2(.375,row),0);
        float4 r2=node_palette.SampleLevel(node_palette_s,float2(.625,row),0);
        float4 r3=node_palette.SampleLevel(node_palette_s,float2(.875,row),0);
        float4x4 nodeMatrix=float4x4(r0,r1,r2,r3);
        world = mul(nodeMatrix,world);
    }
    float4x4 vp = sk_viewproj[o.view_id];
    float2 addr=input.address.xy;
    float2 stepUV=float2(splat_texel,0);
    float4 pa=splat_data.SampleLevel(splat_data_s,addr,0);
    float4 pb=splat_data.SampleLevel(splat_data_s,addr+stepUV,0);
    float4 pc=splat_data.SampleLevel(splat_data_s,addr+2*stepUV,0);
    float4 clipPos = mul(mul(float4(pa.w,pb.w,pc.w,1),world),vp);
    o.gaussian=input.gaussian;
    o.color=float4(0,0,0,0);
    o.position=clipPos;
    // All four vertices take the same branch. Near-plane intersecting Gaussians are approximate.
    if(clipPos.w <= 0.0001) {
        o.position=float4(2,2,2,1);
        return o;
    }
    // Optional center guard before the covariance projection. This can remove
    // legitimate offscreen-centered ellipses, so it is never enabled implicitly.
    if(splat_center_margin>0 && any(abs(clipPos.xy/clipPos.w)>splat_center_margin)) {
        o.position=float4(2,2,2,1);return o;
    }
    float3 a=pa.xyz*splat_scale;
    float3 b=pb.xyz*splat_scale;
    float3 c=pc.xyz*splat_scale;
    // For perspective views, clip w is proportional to camera depth.
    // Reject a center whose depth is within k axial sigmas of the eye plane.
    // This is scale invariant, but approximate; it is NOT a near-plane clip.
    if(splat_near_sigma>0) {
        float3 dw=float3(mul(mul(float4(a,0),world),vp).w,
                         mul(mul(float4(b,0),world),vp).w,
                         mul(mul(float4(c,0),world),vp).w);
        if(clipPos.w<=splat_near_sigma*length(dw)) {o.position=float4(2,2,2,1);return o;}
    }
    o.color=splat_data.SampleLevel(splat_data_s,addr+3*stepUV,0)*sk_inst[id].color;
    o.color.a*=splat_opacity;
    float2 u,v,w;
    if (splat_project_fast>0.5) {
        // Form the two model-space perspective-Jacobian rows once.
        // Same derivative as projectAxis; floating-point reassociation is experimental.
        float4x4 m=mul(world,vp);
        float invW=rcp(clipPos.w);
        float2 ndc=clipPos.xy*invW;
        float3 dw=float3(m[0][3],m[1][3],m[2][3]);
        float3 jx=(float3(m[0][0],m[1][0],m[2][0])-ndc.x*dw)*invW;
        float3 jy=(float3(m[0][1],m[1][1],m[2][1])-ndc.y*dw)*invW;
        u=float2(dot(a,jx),dot(a,jy));
        v=float2(dot(b,jx),dot(b,jy));
        w=float2(dot(c,jx),dot(c,jy));
    } else {
        u=projectAxis(a,clipPos,world,vp);
        v=projectAxis(b,clipPos,world,vp);
        w=projectAxis(c,clipPos,world,vp);
    }
    // C = J A A^T J^T; its Cholesky factor maps a unit Gaussian to the screen ellipse.
    float xx=dot(float3(u.x,v.x,w.x),float3(u.x,v.x,w.x));
    float xy=dot(float3(u.x,v.x,w.x),float3(u.y,v.y,w.y));
    float yy=dot(float3(u.y,v.y,w.y),float3(u.y,v.y,w.y));
    // Reference-style low-pass: C_pixel += variance * I. NDC units differ by axis.
    // Keep opacity unchanged (classic 3DGS dilation, not mass-compensated antialiasing).
    xx+=splat_variance*splat_pixel_x*splat_pixel_x;
    yy+=splat_variance*splat_pixel_y*splat_pixel_y;
    if(splat_max_sigma_px>0) {
        float px=xx/(splat_pixel_x*splat_pixel_x);
        float py=yy/(splat_pixel_y*splat_pixel_y);
        float pxy=xy/(splat_pixel_x*splat_pixel_y);
        float largest=0.5*(px+py+sqrt(max(0.0,(px-py)*(px-py)+4.0*pxy*pxy)));
        float cap=splat_max_sigma_px*splat_max_sigma_px;
        // Preserve the original rejection path. Guard against nonfinite/overflow
        // covariance before attempting the optional spectral clamp.
        if(splat_oversize_mode<0.5) {
            if(largest>cap) {o.position=float4(2,2,2,1);return o;}
        } else {
            if(!(largest>=0 && largest<1e30)) {o.position=float4(2,2,2,1);return o;}
            if(largest>cap) {
                // Clamp both eigenvalues independently in pixel space.
                // C' = small*I + (large-small)*P_major; P_major is a
                // spectral projector, so no unstable eigenvector normalization.
                float gap=length(float2(px-py,2.0*pxy));
                float small=min(cap,max(0.0,0.5*(px+py-gap)));
                float2 diagonal=float2(0.5,0.5);
                float off=0.0;
                if(gap>1e-12) {
                    diagonal=0.5*float2(1.0+(px-py)/gap,1.0-(px-py)/gap);
                    off=pxy/gap;
                }
                float diff=cap-small;
                xx=(small+diff*diagonal.x)*splat_pixel_x*splat_pixel_x;
                yy=(small+diff*diagonal.y)*splat_pixel_y*splat_pixel_y;
                xy=diff*off*splat_pixel_x*splat_pixel_y;
            }
        }
    }
    // Optional opacity-aware bound: alpha below cutoff would be discarded anyway.
    // Defaults retain the test2 geometry and pixel cutoff.
    float radius=splat_radius;
    if (splat_tight_bounds>0.5) {
        radius=min(radius,sqrt(max(0.0,2.0*log(max(o.color.a/splat_alpha_cutoff,1.0)))));
    }
    float2 extent=radius*sqrt(max(float2(xx,yy),float2(0,0)));
    if(any(abs(clipPos.xy/clipPos.w)-extent>1.0) || o.color.a<max(splat_alpha_cutoff,splat_min_opacity)) {
        o.position=float4(2,2,2,1); return o;
    }
    float l00=sqrt(max(xx,1e-12));
    float l10=xy/l00;
    float l11=sqrt(max(yy-l10*l10,1e-12));
    o.gaussian=input.gaussian*(radius/3.0);
    float2 offset=float2(l00*o.gaussian.x,l10*o.gaussian.x+l11*o.gaussian.y);
    if(splat_clip_enabled>0.5) {
        float3 n=float3(splat_clip_x,splat_clip_y,splat_clip_z);
        float3 d=float3(dot(mul(float4(a,0),world).xyz,n),
                        dot(mul(float4(b,0),world).xyz,n),
                        dot(mul(float4(c,0),world).xyz,n));
        float2 q=float2(dot(float3(u.x,v.x,w.x),d),dot(float3(u.y,v.y,w.y),d));
        float k0=q.x/l00, k1=(q.y-l10*k0)/l11;
        float centerDistance=dot(mul(float4(pa.w,pb.w,pc.w,1),world).xyz,n)+splat_clip_d;
        o.plane_distance=centerDistance+dot(float2(k0,k1),o.gaussian);
    }
    o.position.xy += offset * clipPos.w;
    return o;
}
float4 ps(VertexOut input) : SV_TARGET {
    clip(input.plane_distance);
    float radius2=dot(input.gaussian,input.gaussian);
    clip(splat_radius*splat_radius-radius2);
    float alpha=min(0.99,input.color.a*exp(-0.5*radius2));
    clip(alpha-splat_alpha_cutoff);
    return float4(input.color.rgb,alpha); // straight alpha; StereoKit Transparency.Blend
}
