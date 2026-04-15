#ifndef SAMPLE_GLOBAL_WIND_3D_INCLUDED
#define SAMPLE_GLOBAL_WIND_3D_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

float4 _WindVolumeCenterPosition;
float _WindVolumeVoxelSize;
float4 _StaticWind; // xyz = normalized direction, w = strength
TEXTURE3D(_GlobalWindVolume3D); SAMPLER(sampler_GlobalWindVolume3D);

float3 CalculateWindTextureUVW(float3 positionWS)
{
    float3 windPosMinWS = _WindVolumeCenterPosition.xyz - float3(15.5, 7.5, 15.5) * _WindVolumeVoxelSize;
    float3 windVolumeSize = float3(32, 16, 32) * _WindVolumeVoxelSize;
    return (positionWS - windPosMinWS) / windVolumeSize;
}

// SampleWind = StaticWind + DynamicWind[pos]  (God of War GDC)
// 返回: xyz = 归一化总风向, w = 总风速
float4 SampleWindVolume(float3 positionWS)
{
    float3 uvw = CalculateWindTextureUVW(positionWS);
    float3 dynamicWind = SAMPLE_TEXTURE3D_LOD(_GlobalWindVolume3D, sampler_GlobalWindVolume3D, uvw, 0).xyz;

    float3 staticWind = _StaticWind.xyz * _StaticWind.w;
    float3 totalWind = staticWind + dynamicWind;

    float mag = length(totalWind);
    float3 dir = mag > 0.001 ? totalWind / mag : float3(0, 0, 1);
    return float4(dir, mag);
}

#endif
