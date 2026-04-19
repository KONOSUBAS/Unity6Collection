#ifndef PRECIPITATION_INCLUDED
#define PRECIPITATION_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "../../../../../Shader/GlobalWind/SampleGlobalWind3D.hlsl"

#if defined (RAIN)
// creates a rotation matrix around the axis of 90 degrees
// (only needded for the second rain quad)
float4x4 rotationMatrix90(float3 axis) {    
    float ocxy = axis.x * axis.y;
    float oczx = axis.z * axis.x;
    float ocyz = axis.y * axis.z;
    return float4x4(
        axis.x * axis.x, ocxy - axis.z, oczx + axis.y, 0.0,
        ocxy + axis.z, axis.y * axis.y, ocyz - axis.x, 0.0,
        oczx - axis.y, ocyz + axis.x, axis.z * axis.z, 0.0,
        0.0, 0.0, 0.0, 1.0
    );
}
#endif

TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
TEXTURE2D(_RainDirDepthTex); SAMPLER(sampler_RainDirDepthTex);

#define VERTEX_THRESHOLD_LEVELS 4

float _GridSize;
float _Amount;
float _FallSpeed;

float _MaxTravelDistance;

float2 _FlutterFrequency;
float2 _FlutterSpeed;
float2 _FlutterMagnitude;

float4 _Color;
float4 _ColorVariation;
float2 _SizeRange; 

float2 _CameraRange;

float4x4 _WindRotationMatrix;

// 与 GlobalWind3D 联动：稳态近似 v ∝ g_ws + k * V_air（k 为 Stokes/拖拽耦合，雨小雪大）
// _PrecipitationWindVelocityScale：把 SampleWindVolume 的 w 映射到与 _FallSpeed 同量纲的「风贡献」
// _PrecipitationGravityFallScale：相对终端下落强度（雪 < 1）
float _PrecipitationUseGlobalWind3D;
float _PrecipitationWindVelocityScale;
float _PrecipitationWindStokes;
float _PrecipitationGravityFallScale;
float4x4 _RainDirViewMatrix;
float4x4 _RainDirVP;
float4 _RainDirDepthParams; // x = farDistance, y = depthBiasWS, z = enabled, w = unused

struct MeshData
{
    float4 vertex : POSITION;
    float4 uv : TEXCOORD0;
    uint instanceID : SV_InstanceID;
};

// vertex shader, just pass along the mesh data to the geometry function
MeshData vert(MeshData meshData)
{
    return meshData; 
}

// structure that goes from the geometry shader to the fragment shader
struct g2f
{
    float4 pos : SV_POSITION;
    float3 Sh  : TEXCOORD1;
    float4 uv  : TEXCOORD0; // uv.xy, opacity, color variation amount
    float3 positionWS : TEXCOORD2;
    UNITY_VERTEX_OUTPUT_STEREO
};

void AddVertex (inout TriangleStream<g2f> stream, float3 vertex, float2 uv, float colorVariation, float opacity)
{      
    // initialize the struct with information that will go
    // form the vertex to the fragment shader
    g2f OUT;

    // unity specific
    ZERO_INITIALIZE(g2f, OUT);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
    OUT.pos = TransformObjectToHClip(vertex);
    OUT.Sh = SampleSH(float3(0, 1, 0));
    OUT.positionWS = TransformObjectToWorld(vertex);
    // transfer the uv coordinates
    OUT.uv.xy = uv;    

    // we put `opacity` and `colorVariation` in the unused uv vector elements
    // this limits the amount of attributes we need going between the vertex
    // and fragment shaders, which is good for performance
    OUT.uv.z = opacity;
    OUT.uv.w = colorVariation;

    stream.Append(OUT);
}

void CreateQuad (inout TriangleStream<g2f> stream, float3 bottomMiddle, float3 topMiddle, float3 perpDir, float colorVariation, float opacity)
{    
    AddVertex (stream, bottomMiddle - perpDir, float2(0, 0), colorVariation, opacity);
    AddVertex (stream, bottomMiddle + perpDir, float2(1, 0), colorVariation, opacity);
    AddVertex (stream, topMiddle - perpDir, float2(0, 1), colorVariation, opacity);
    AddVertex (stream, topMiddle + perpDir, float2(1, 1), colorVariation, opacity);
    stream.RestartStrip();
}

float2 SamplePrecipitationNoise(float3 gridPosOS, float2 uv)
{
    return float2(
        frac(SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, uv, 0).r + (gridPosOS.x + gridPosOS.z)),
        frac(SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, uv.yx * 2, 0).r + (gridPosOS.x * gridPosOS.z))
    );
}

struct PrecipitationTrajectory
{
    float3 anchorOS;
    float3 downDirOS;
    float3 flutterBiOS;
    float3 flutterTanOS;
    float fallScalar;
};

PrecipitationTrajectory BuildPrecipitationTrajectory(float3 gridPosOS, float2 noise)
{
    PrecipitationTrajectory trajectory;
    trajectory.anchorOS = float3(gridPosOS.x, _GridSize * 0.5, gridPosOS.z);

    float3x3 windRotation = (float3x3)_WindRotationMatrix;
    if (_PrecipitationUseGlobalWind3D > 0.5)
    {
        float3 anchorBaseOS = float3(gridPosOS.x, 0, gridPosOS.z);

        float3 gArtistOS = mul(windRotation, float3(0, -1, 0));
        float3 gArtistWS = mul((float3x3)unity_ObjectToWorld, gArtistOS);

        float3 sampleWS = TransformObjectToWorld(anchorBaseOS);
        float4 gv = SampleWindVolume(sampleWS);
        float3 windVelWS = gv.xyz * gv.w * _PrecipitationWindVelocityScale;

        float3 gHatWS = normalize(gArtistWS + 1e-5);
        float3 motionVecWS = gHatWS + windVelWS * _PrecipitationWindStokes;
        float motionLen = length(motionVecWS);
        float3 motionDirWS = motionLen > 1e-5 ? (motionVecWS / motionLen) : gHatWS;

        trajectory.downDirOS = normalize(mul((float3x3)GetWorldToObjectMatrix(), motionDirWS) + 1e-5);
        trajectory.fallScalar = (_Time.y + 10000) * _FallSpeed * (1.0 + noise.y) * _PrecipitationGravityFallScale;
    }
    else
    {
        trajectory.downDirOS = normalize(mul(windRotation, float3(0, -1, 0)));
        trajectory.fallScalar = (_Time.y + 10000) * (_FallSpeed + (_FallSpeed * noise.y));
    }

    float3 refAxis = abs(trajectory.downDirOS.y) < 0.92 ? float3(0, 1, 0) : float3(1, 0, 0);
    trajectory.flutterBiOS = normalize(cross(refAxis, trajectory.downDirOS));
    trajectory.flutterTanOS = normalize(cross(trajectory.downDirOS, trajectory.flutterBiOS));
    return trajectory;
}

float3 EvaluatePrecipitationFlutterOffset(PrecipitationTrajectory trajectory, float travelDistance, float2 noise)
{
    float2 phase = travelDistance * noise.yx * _FlutterFrequency + ((_FlutterSpeed + (_FlutterSpeed * noise)) * _Time.y);
    float2 flutter = float2(sin(phase.x), cos(phase.y)) * _FlutterMagnitude;
    return trajectory.flutterBiOS * flutter.x + trajectory.flutterTanOS * flutter.y;
}

float3 EvaluatePrecipitationPositionOS(PrecipitationTrajectory trajectory, float2 noise)
{
    float travelDistance;
    travelDistance = fmod(trajectory.fallScalar + noise.x, max(_MaxTravelDistance, 1e-5));
    return trajectory.anchorOS + trajectory.downDirOS * travelDistance + EvaluatePrecipitationFlutterOffset(trajectory, travelDistance, noise);
}

#if defined(RAIN)
float ComputeRainVisibility(float3 positionWS)
{
    float enabled = step(0.5, _RainDirDepthParams.z);

    float4 occClip = mul(_RainDirVP, float4(positionWS, 1.0));
    float invW = rcp(max(abs(occClip.w), 1e-6));
    float2 occUv = occClip.xy * invW * 0.5 + 0.5;
    float insideMap = step(0.0, occUv.x) * step(0.0, occUv.y) * step(occUv.x, 1.0) * step(occUv.y, 1.0);

    float sceneDepthN = SAMPLE_TEXTURE2D_LOD(_RainDirDepthTex, sampler_RainDirDepthTex, saturate(occUv), 0).r;
    float farDistance = max(_RainDirDepthParams.x, 1e-5);
    float particleDepthWS = -mul(_RainDirViewMatrix, float4(positionWS, 1.0)).z;
    float sceneDepthWS = sceneDepthN * farDistance - _RainDirDepthParams.y;

    float noHit = step(0.9999, sceneDepthN);
    float aboveSurface = step(particleDepthWS, sceneDepthWS);
    float occluded = enabled * insideMap * (1.0 - max(noHit, aboveSurface));
    return 1.0 - occluded;
}
#endif

/*
    this geom function actually builds the quad from each vertex in the
    mesh. so this function runs once for each "rain drop" or "snowflake"
*/
#if defined(RAIN)
[maxvertexcount(8)] // rain draws 2 quads
#else
[maxvertexcount(4)] // snow draws one quad that's billboarded towards the camera
#endif
void geom(point MeshData IN[1], inout TriangleStream<g2f> stream) {    

    MeshData meshData = IN[0];

    UNITY_SETUP_INSTANCE_ID(meshData);

    // the position of the snowflake / raindrop
    float3 gridPosOS = meshData.vertex.xyz;
    // make sure the position is spread out across the entire grid, the original vertex position
    // is normalized to a plane in the -.5 to .5 range
    gridPosOS.xz *= _GridSize;

    // samples 2 separate noise values so we get some variation
    float2 noise = SamplePrecipitationNoise(gridPosOS, meshData.uv.xy);
    
    float vertexAmountThreshold = meshData.uv.z;
    // add some noise to the threshold
    vertexAmountThreshold *= noise.y;
    if (vertexAmountThreshold > _Amount)
        return;

    PrecipitationTrajectory trajectory = BuildPrecipitationTrajectory(gridPosOS, noise);
    float3 pos = EvaluatePrecipitationPositionOS(trajectory, noise);

    float3 positionWS = TransformObjectToWorld(pos);

    #if defined(RAIN)
    if (ComputeRainVisibility(positionWS) <= 0.0)
        return;
    #endif

    float3 cameraPositionWS = GetCameraPositionWS();
    float3 vectorFromCam = positionWS - cameraPositionWS;
    float distanceToCam = length(vectorFromCam);
    float distanceForFade = distanceToCam;
    float3 vectorFromCamDir = distanceToCam > 1e-5 ? (vectorFromCam / distanceToCam) : float3(0, 0, 1);
    float3 camForwardVector = normalize(mul((float3x3)unity_CameraToWorld, float3(0,0,1)));
    // Only cull particles that are truly behind the camera.
    // The old 0.5 threshold removed a large cone in front of the camera and caused rain to pop/disappear while rotating.
    if (dot(camForwardVector, vectorFromCamDir) <= 0.0f)
    {
        return;
    }

    #if defined (RAIN)
    float3 rainAxisWS = normalize(mul((float3x3)unity_ObjectToWorld, trajectory.downDirOS));
    float axialDistance = dot(vectorFromCam, rainAxisWS);
    float3 radialVector = vectorFromCam - rainAxisWS * axialDistance;
    distanceForFade = length(radialVector);
    #endif

    float opacity = 1.0;
    
    // fade out as the amount reaches the limit for this vertex threshold
    float vertexAmountThresholdFade = min((_Amount - vertexAmountThreshold) * VERTEX_THRESHOLD_LEVELS, 1);
    opacity *= vertexAmountThresholdFade;
    
    // produces a value between 0 and 1 corresponding to where the distance to camera is within
    // the Camera Distance range (1 when at or below minimum, 0 when at or above maximum)
    // this way the particle fades out as it get's too far, and doesnt just pop out of existence
    float camDistanceInterpolation = 1.0 - min(max(distanceForFade - _CameraRange.x, 0) / max(_CameraRange.y - _CameraRange.x, 1e-5), 1);
    opacity *= camDistanceInterpolation;
    
    if (opacity <= 0)
        return;

    // calculate the color variation based on the position, time, and some randomness
    // and multiply it by the amount the user specified (in the color variation alpha channel)
    // (from speed tree)
    float colorVariation = (sin(noise.x * (pos.x + pos.y * noise.y + pos.z + _Time.y * 2)) * .5 + .5) * _ColorVariation.a;

    // choose a size multiplier randomly
    float2 quadSize = lerp(_SizeRange.x, _SizeRange.y, noise.x);

    #if defined (RAIN)
    // rain is skinny along the x axis
    quadSize.x *= .01;
    float3 quadUpDirection = -trajectory.downDirOS;
    float3 topMiddle = pos + quadUpDirection * quadSize.y;
    float3 refUp = abs(dot(quadUpDirection, float3(0, 1, 0))) < 0.92 ? float3(0, 1, 0) : float3(1, 0, 0);
    float3 rightDirection = normalize(cross(refUp, quadUpDirection)) * (.5 * quadSize.x);
    if (dot(rightDirection, rightDirection) < 1e-8)
        rightDirection = float3(.5 * quadSize.x, 0, 0);
    #else
    // snow is billboarded, that means the quad always faces the camera
    float3 quadUpDirection = UNITY_MATRIX_IT_MV[1].xyz; // inverse transpose of model view matrix, row 2, xyz == world space camera y axis direction
    float3 topMiddle = pos + quadUpDirection * quadSize.y;
    float3 rightDirection = UNITY_MATRIX_IT_MV[0].xyz * .5 * quadSize.x; // inverse transpose of model view matrix, row 1, xyz == world space camera x axis direction
    #endif
    
    CreateQuad (stream, pos, topMiddle, rightDirection, colorVariation, opacity);
    #if defined (RAIN)
    // rain draws 2 quads perpendicular to eachotehr
    rightDirection = mul((float3x3)rotationMatrix90(quadUpDirection), rightDirection);
    CreateQuad (stream, pos, topMiddle, rightDirection, colorVariation, opacity);
    #endif
}

float4 frag(g2f IN) : SV_Target {
    float4 color = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv.xy) * _Color;
    
    // add hue variation (taken from speed tree)
    float colorVariationAmount = IN.uv.w;
    float3 shiftedColor = lerp(color.rgb, _ColorVariation.rgb, colorVariationAmount);
    float maxBase = max(color.r, max(color.g, color.b));
    float newMaxBase = max(shiftedColor.r, max(shiftedColor.g, shiftedColor.b));
    // preserve vibrance
    color.rgb = saturate(shiftedColor * (maxBase / max(newMaxBase, 1e-4))) * _MainLightColor + IN.Sh;
    
    color.a *= IN.uv.z; // uv.z == opacity
    // Premultiplied alpha output to avoid dark/black fringes on transparent particle edges.
    color.rgb *= color.a;
    return color;
}


#endif
