// FoliageWind.hlsl
// 植被风场运动方法库
//
// 逆向自 tree_vs.txt（SPIR-V 反编译树木顶点着色器）
//
// ── 坐标空间约定 ──────────────────────────────────────────────────────────────
//   所有位置参数均为世界空间 (World Space)
//
// ── 顶点色通道约定 ────────────────────────────────────────────────────────────
//   vertexColor.r  保留（不参与风计算）
//   vertexColor.g  枝干权重 Branch Weight  [0, 1]  0=主干根部, 1=枝梢末端
//   vertexColor.b  树叶权重 Leaf Weight    [0, 1]
//   vertexColor.a  主干距离 Trunk Distance [0, 1]  0=根部, 1=枝梢（控制摆动遮罩）
//
// ── 贴图输入 ─────────────────────────────────────────────────────────────────
//   WindNoise.xy   2D 风向噪声图，xy 通道存储水平面风向扰动
//                  采样结果 [-0.5, 0.5]（内部已 -0.5 居中处理）
//
// ── 不包含 ───────────────────────────────────────────────────────────────────
//   InteractionMap 相关逻辑（由调用方在外部处理后，以 windDir/windStrength 形式传入）

#ifndef FOLIAGE_WIND_HLSL
#define FOLIAGE_WIND_HLSL

// =============================================================================
// Section 1  基础工具函数
// =============================================================================

// 利用世界坐标为每棵树生成唯一的摆动相位
// 避免整片树林同步摆动，产生自然的随机感
// pivotWorld: 树木 pivot（根部）世界坐标
// 返回: 相位偏移（弧度）
float FW_TreePhase(float3 pivotWorld, float uvPhaseOffset = 0.0)
{
    return (dot(pivotWorld, float3(0.08, -0.03, 0.08)) + uvPhaseOffset) * 6.28318530718;
}

// 风力强度的非线性响应映射
//
// 原始 shader 对风力强度使用三次贝塞尔曲线，将其分为两个维度：
//   swayBase   静止风压下的常量偏置（树梢有稳定倾斜，而非回归原点），s = sat(windStr*0.2)，值为 s²
//   swayShape  动态摆动波形的幅度增益，弱风增益接近 0，强风接近 1，值为 1-(1-s)³
//
// 对应 shader 中:
//   _908 = saturate(_866 * 0.2)
//   _909 = _908 * _908          → swayBase
//   _913 = 1 - (1-_908)^3      → swayShape
void FW_WindResponse(float windStrength, out float swayBase, out float swayShape)
{
    float s    = saturate(windStrength * 0.2);
    float invS = 1.0 - s;
    swayBase   = s * s;
    swayShape  = 1.0 - invS * invS * invS;
}

// 采样 WindNoise 贴图，返回居中后的 xy 风向扰动 [-0.5, 0.5]
//
// UV 构成: worldXZ * uvScale + (0.1 * timeOffset * timeSpeed, 0)
// 对应 shader:
//   _883 = mix(vertex.xz, pivot.xz, _34._m50) * _34._m52          (UV 基础)
//   _889 = texture(windNoise, 0.1*_875*_34._m49 + _883).xy - 0.5  (采样)
//
// worldXZ    : 采样位置（可 lerp(vertex.xz, pivot.xz, blend)）
// timeOffset : 风时间偏移（含 interaction 叠加量，对应 _875）
// timeSpeed  : 风噪声时间推进速度（_34._m49）
// uvScale    : 贴图 UV 缩放（_34._m52，越大风场越细碎）
float2 FW_SampleWindNoise(
    Texture2D windNoiseTex, SamplerState linearRepeat,
    float2 worldXZ,
    float timeOffset, float timeSpeed, float uvScale)
{
    float2 uv = worldXZ * uvScale
              + float2(0.1 * timeOffset * timeSpeed, 0.0);
    return windNoiseTex.SampleLevel(linearRepeat, uv, 0).xy - 0.5;
}

// 绕任意归一化轴旋转 angle 弧度的旋转矩阵（行向量约定）
//
// 使用: rotated = mul(rowVec, FW_RotationMatrix(axis, angle))
// 等价于 GLSL 的 rowVec * mat3(col0, col1, col2)，其中 col 为 Rodrigues 矩阵各行
// 即此函数返回标准 Rodrigues 矩阵 R 的转置（HLSL 行主序行向量约定所需）
float3x3 FW_RotationMatrix(float3 axis, float angle)
{
    float s   = sin(angle);
    float c   = cos(angle);
    float omc = 1.0 - c;
    float3 a  = axis;
    return float3x3(
        omc*a.x*a.x + c,       omc*a.x*a.y + a.z*s,   omc*a.x*a.z - a.y*s,
        omc*a.x*a.y - a.z*s,   omc*a.y*a.y + c,        omc*a.y*a.z + a.x*s,
        omc*a.x*a.z + a.y*s,   omc*a.y*a.z - a.x*s,   omc*a.z*a.z + c
    );
}

// =============================================================================
// Section 2  主干摆动 Trunk Sway
// =============================================================================
//
// 以 pivot 为旋转中心，绕「与风向及世界 up 都正交」的轴旋转（3D 风向时不再锁在水平轴）
// 摆动角度由 sin(time*freq+phase) 驱动，经非线性映射后受风力强度和顶点遮罩调制
//
// 对应 shader 段：_933（摆动角度）→ _967（世界空间偏移量）
//
// vertexWorld   顶点世界坐标
// pivotWorld    树木根部 pivot 世界坐标（旋转中心）
// windDir       归一化风向（世界空间，可含 Y；由调用方处理 interaction 后传入）
// windStrength  风力强度（interaction 叠加后的值）
// timeOffset    风时间偏移（含 interaction 叠加，对应 _875 = _22._m47.y + interactionAcc）
// treePhase     FW_TreePhase 的输出
// frequency     主干摆动频率（_34._m42）
// amplitude     摆动幅度，单位度数乘子（_34._m41）
// trunkMask     主干顶点遮罩 saturate(vcA - threshold)，根部=0 不参与旋转
// 返回: 世界空间顶点位置偏移量
float3 FW_TrunkSway(
    float3 vertexWorld, float3 pivotWorld,
    float3 windDir,
    float windStrength, float timeOffset, float treePhase,
    float frequency, float amplitude,
    float trunkMask)
{
    float swayBase, swayShape;
    FW_WindResponse(windStrength, swayBase, swayShape);

    // sin 驱动摆动角度（弧度）
    // 对应: radians((((sin(time*freq+phase)*swayShape)*0.5 + swayBase) * windStr * amp) * mask)
    float angle = radians(
        (((sin(timeOffset * frequency + treePhase) * swayShape) * 0.5 + swayBase)
        * windStrength * amplitude) * trunkMask
    );

    // 旋转轴：up × windDir（树在垂直于风向的平面内弯曲）；风近似竖直时退回水平轴
    float3 up = float3(0.0, 1.0, 0.0);
    float3 rotAxis = cross(up, windDir);
    float  la = length(rotAxis);
    if (la > 1e-5)
        rotAxis /= la;
    else
        rotAxis = normalize(float3(windDir.z, 0.0, -windDir.x));

    float3 offset  = vertexWorld - pivotWorld;
    float3 rotated = mul(offset, FW_RotationMatrix(rotAxis, angle));
    return rotated - offset;
}

// =============================================================================
// Section 3  枝干摇摆 Branch Sway
// =============================================================================
//
// 1) 有枢轴时：风噪声仅在「枝干枢轴」世界 XZ 上采样一次，同一簇顶点共享同一噪声，
//    再绕枢轴刚体旋转 + 弯矩，避免同枝上逐顶点噪声不一致造成的拉伸。
// 2) 无枢轴：绕树根球面摆动（与旧版一致）。
//
// branchPivotWorld  枝干关节/叶簇附着点世界坐标（与 FoliageWindInput.leafPivotWorld 同源）
// hasBranchPivot    枢轴与顶点是否分离（由 FW_Compute 传入）
float3 FW_BranchSway(
    float3 vertexWorld,
    float3 pivotWorld,
    float3 branchPivotWorld,
    bool hasBranchPivot,
    float3 windDir,
    float2 windNoiseXY,
    float windStrength,
    float windTimeOffset,
    float treePhase,
    float trunkFrequency,
    Texture2D windNoiseTex, SamplerState windNoiseSampler,
    float windTimeSpeed, float windNoiseUVScale,
    float branchWeight, float branchMultiplier,
    float trunkPhaseMask)
{
    float swayBase, swayShape;
    FW_WindResponse(windStrength, swayBase, swayShape);

    float windTimeSample = windStrength * 0.25;
    float branchW2       = branchWeight * branchWeight;
    if (branchW2 < 1e-6 || trunkPhaseMask < 1e-6)
        return float3(0.0, 0.0, 0.0);

    float3 perpDir = normalize(cross(float3(0.0, 1.0, 0.0), windDir));

    // ── 有 UV 枢轴：枢轴锚定噪声 + 绕枢轴旋转（弹簧感）──────────────────────
    if (hasBranchPivot)
    {
        float3 anchor = branchPivotWorld;
        float3 arm    = vertexWorld - anchor;
        float  armLen = length(arm);
        if (armLen < 0.0001)
            return float3(0.0, 0.0, 0.0);

        float3 armN = arm / armLen;
        // 弯折轴：同时受风向与臂向量约束，避免与臂共线
        float3 bendAxis = normalize(cross(windDir, armN));
        if (dot(bendAxis, bendAxis) < 1e-8)
            bendAxis = perpDir;

        // 仅枢轴 XZ 采样：同一枝干簇内所有顶点共用 branchNoise，刚体式摆动不拉伸
        float2 branchNoise = FW_SampleWindNoise(
            windNoiseTex, windNoiseSampler,
            anchor.xz,
            windTimeOffset, windTimeSpeed, windNoiseUVScale);

        float branchPhase = FW_TreePhase(anchor, 0.0);
        // 枝干略快于主干、并带二次谐波 → 弹簧/次级振动感
        float f0 = trunkFrequency * 1.75;
        float f1 = trunkFrequency * 3.55;
        float osc = sin(windTimeOffset * f0 + branchPhase) * 0.62
                  + sin(windTimeOffset * f1 + branchPhase * 1.37 + branchNoise.y * 6.28318) * 0.28;

        float noiseTwist = (branchNoise.x * 3.0) * swayShape + (branchNoise.y * 2.2) * (0.35 + swayBase);

        float angleRad = radians(
            branchMultiplier * (9.0 + windTimeSample * 14.0) * branchW2 * trunkPhaseMask
            * ((osc * swayShape * 0.85 + noiseTwist * 0.45) + swayBase * 0.35));

        float3 rotatedArm = mul(arm, FW_RotationMatrix(bendAxis, angleRad));
        float3 posA       = anchor + rotatedArm;

        // 弯矩与上面同源噪声，仍锚在枢轴（不用树根 windNoiseXY，避免与簇内采样不一致）
        float3 noiseVec = windDir * (branchNoise.x * 2.2) + perpDir * (branchNoise.y * 2.2);
        float  bendMag = branchW2 * branchMultiplier * (0.22 + windTimeSample * 0.35) * trunkPhaseMask;
        float3 posB      = posA + noiseVec * bendMag;
        float3 newDir   = normalize(posB - anchor);
        return anchor + newDir * armLen - vertexWorld;
    }

    // ── 无枢轴：原绕树根球面摆动 ─────────────────────────────────────────────
    float3 vertexFromPivot = vertexWorld - pivotWorld;
    float  distFromPivot   = length(vertexFromPivot);
    if (distFromPivot < 0.001) return float3(0.0, 0.0, 0.0);

    float3 noiseVec = windDir * (windNoiseXY.x * 3.0)
                    + perpDir * (windNoiseXY.y * 3.0);

    float amplitude = branchW2 * branchMultiplier
                    * (0.5 + windTimeSample) * trunkPhaseMask;

    float3 displaced = vertexWorld + noiseVec * amplitude;
    float3 newPos    = pivotWorld + normalize(displaced - pivotWorld) * distFromPivot;

    return newPos - vertexWorld;
}

// =============================================================================
// Section 4  树叶颤动 Leaf Flutter
// =============================================================================
//
// 使用四倍频正弦驱动振幅标量；位移方向：
//   - 地面草：沿风向（旧版）
//   - 树叶：参考 Zoro VegetationShadingModel — spherical_noise33 式「任意世界向」噪声为主，
//     风向为小偏置叠加，而不是把整段颤动只锁在 windDir 上
// 保持叶片到枝端的距离不变（球面约束），避免叶片拉伸/压缩
//
// 频率构成（四倍频叠加）:
//   树叶模式: 幅度递减 (0.5, 0.25, 0.125, 0.0625)，高频分量更弱，模拟叶片质量感
//   地面草模式: 均匀幅度 (0.25, 0.25, 0.25, 0.25)，所有频率平等，更轻盈
//
// 对应 shader 段：_1002（树叶新方向）→ _1013（叶片偏移叠加到主干偏移）
//
// windNoiseTex     WindNoise 贴图
// linearRepeat     线性重复采样器
// sampleWorldXZ    噪声采样位置 XZ（建议 lerp(vertex.xz, leafPivot.xz, blend)）
// sampleWorldY     采样位置 Y（地面草模式下用于调制 UV，避免水平分层）
// windDir          归一化风向
// windStrength     风力强度
// timeOffset       风时间偏移（对应各层级的 _22._m47.y 或 _22._m59.y）
// leafFrequency    树叶颤动频率，控制基础相位推进速率（_34._m46）
// leafAmplitude    树叶颤动幅度（_34._m45）
// leafWeight       顶点色 B 通道（树叶权重 0-1）
// vertexWorld      顶点世界坐标
// leafPivotWorld   叶片枢轴世界坐标（枝端，由 UV2/UV3 编码的偏移经实例矩阵变换而来）
// isGroundPlant    true=地面草，使用 Y 轴调制 UV 并均匀幅度；false=树叶，递减幅度
// 返回: 世界空间顶点位置偏移量
float3 FW_LeafFlutter(
    Texture2D windNoiseTex, SamplerState linearRepeat,
    float2 sampleWorldXZ, float sampleWorldY,
    float3 windDir,
    float windStrength, float timeOffset,
    float leafFrequency, float leafAmplitude,
    float leafWeight,
    float3 vertexWorld, float3 leafPivotWorld,
    bool isGroundPlant)
{
    float swayBase, swayShape;
    FW_WindResponse(windStrength, swayBase, swayShape);

    // 地面草：用 Y 坐标调制 UV，避免同一高度的草同相位
    // 树叶：直接放大 XZ 坐标以提高噪声细节
    // 对应 shader: mix(_976 * 2.0, (_973.yy + _976) * 0.02, isGroundPlant)
    float2 noiseUV = isGroundPlant
        ? (float2(sampleWorldY, sampleWorldY) + sampleWorldXZ) * 0.02
        :  sampleWorldXZ * 2.0;

    // 仅使用 Y 通道驱动相位（与旧版一致）
    float windSampleY = windNoiseTex.SampleLevel(linearRepeat, noiseUV, 0).y;

    // 基础相位 = 风噪声 * 展开系数 + 时间推进
    // 对应 shader: windSample.y * 25.1327 + _22._m47.y * _34._m46
    float basePhase = windSampleY * 25.1327 + timeOffset * leafFrequency;

    // 四倍频正弦叠加（1x, 0.5x, 0.25x, 0.125x 频率）
    float4 freqs   = float4(1.0, 0.5, 0.25, 0.125) * basePhase;
    float4 ampMuls = isGroundPlant
        ? float4(0.25, 0.25, 0.25, 0.25)
        : float4(0.5, 0.25, 0.125, 0.0625);
    float flutter = dot(sin(freqs), ampMuls);

    // 合并静止偏置与动态振荡
    // 对应 shader: (0.5 * flutter * _913) + _909
    float totalFlutter = (0.5 * flutter * swayShape) + swayBase;

    // 树叶权重：地面草线性响应，树叶二次方（更强的 near-zero 抑制）
    // 对应 shader: _214 ? _6.z : (_6.z * _6.z)
    float lw = isGroundPlant ? leafWeight : leafWeight * leafWeight;

    float amp = totalFlutter * lw * leafAmplitude;
    float3 flutterDisp;

    if (isGroundPlant)
    {
        // 草：仍以风向为主（与旧版一致）
        flutterDisp = windDir * amp;
    }
    else
    {
        // 树/叶：模拟 Zoro「spherical_noise33」— 三轴用不同 2D 投影 + 时间偏移采样，得到非共线 float3
        // （Zoro 源码：result.x=simplex12(xy), y=simplex12(yz), z=simplex12(zx)）
        float3 pws = float3(sampleWorldXZ.x, sampleWorldY, sampleWorldXZ.y);
        float tu = timeOffset * leafFrequency;
        float2 u0 = pws.xy * 0.11 + tu * float2(1.6, 0.2);
        float2 u1 = pws.yz * 0.11 + tu * float2(0.2, 1.6);
        float2 u2 = pws.zx * 0.11 + tu * float2(1.1, 1.1);
        float3 sn = float3(
            windNoiseTex.SampleLevel(linearRepeat, u0, 0).x,
            windNoiseTex.SampleLevel(linearRepeat, u1, 0).y,
            windNoiseTex.SampleLevel(linearRepeat, u2, 0).x) - 0.5;

        float3 isoPart = sn * amp * (0.88 * swayShape + 0.32 * swayBase);
        // 风向：弱偏置（对应 Zoro 里 windDirection * ... 叠在噪声之后）
        float3 windPart = windDir * amp * (0.26 + 0.2 * swayShape);
        flutterDisp = isoPart + windPart;
    }

    // 球面约束：叶片新方向 = (顶点 + 颤动位移) - leafPivot，归一化后乘以原始距离
    // 对应 shader:
    //   _1002 = (_187 + _871 * flutter) - _211
    //   newPos = _211 + normalize(_1002) * length(_187 - _211)
    float3 leafVec   = (vertexWorld + flutterDisp) - leafPivotWorld;
    float  pivotDist = length(vertexWorld - leafPivotWorld);
    float3 newVertex = leafPivotWorld + normalize(leafVec) * pivotDist;

    return newVertex - vertexWorld;
}

// =============================================================================
// Section 5  统一入口
// =============================================================================

// 全部风场参数打包结构体
// 调用方负责：
//   1. 从 interaction 逻辑计算出 windDir / windStrength / windTimeOffset 后传入
//   2. 将 UV2/UV3 编码的 leafPivot 偏移通过实例矩阵变换为 leafPivotWorld
struct FoliageWindInput
{
    // ── 顶点色（预先从 VertexColor 读取）────────────────────────────────────────
    float vcBranch;          // G 通道：枝干权重 [0, 1]
    float vcLeaf;            // B 通道：树叶权重 [0, 1]
    float vcTrunk;           // A 通道：主干距离 [0, 1]，0=根部

    // ── 世界空间位置 ─────────────────────────────────────────────────────────────
    float3 vertexWorld;      // 顶点世界坐标
    float3 pivotWorld;       // 树根 pivot 世界坐标（主干旋转中心）
    float3 leafPivotWorld;   // 叶片枝端 pivot 世界坐标
                             // 来自 UV2/UV3 编码的对象空间偏移经实例矩阵变换
                             // 若与 vertexWorld 相同则跳过叶片颤动计算

    // ── 风场（调用方计算 interaction 后传入）───────────────────────────────────
    float3 windDir;          // 归一化风向（世界 XZ 平面）
    float  windStrength;     // 风力强度（无量纲，由 amplitude 参数控制输出量级）
    float  windTimeOffset;   // 风时间偏移（含 interaction 叠加后的 _875 等价值）

    // ── 贴图 ─────────────────────────────────────────────────────────────────────
    Texture2D    windNoiseTex;
    SamplerState windNoiseSampler;

    // ── 采样位置插值控制 ─────────────────────────────────────────────────────────
    float  uvPivotBlend;     // 主干/枝干噪声 UV 采样：lerp(vertex,pivot,x).xz    (_34._m50)
    float  leafPivotBlend;   // 树叶颤动噪声：lerp(vertex,leafPivot,x)；树木建议 1=枢轴锚定同叶同相

    // ── 主干参数 ─────────────────────────────────────────────────────────────────
    float  trunkFrequency;       // 摆动频率                                        (_34._m42)
    float  trunkAmplitude;       // 摆动幅度（度数乘子）                            (_34._m41)
    float  trunkMaskThreshold;   // 主干遮罩截断阈值，低于此值的顶点不参与主干旋转  (_34._m43)

    // ── 枝干参数 ─────────────────────────────────────────────────────────────────
    float  branchMultiplier;     // 枝干摆动幅度乘子                                (_34._m48)
    float  branchFreqFactor;     // 已废弃（原低频偏置，新实现不使用）保留字段以保持结构兼容

    // ── 树叶参数 ─────────────────────────────────────────────────────────────────
    float  leafAmplitude;        // 树叶颤动幅度                                    (_34._m45)
    float  leafFrequency;        // 树叶颤动频率                                    (_34._m46)
    bool   isGroundPlant;        // true=地面草植物，false=树叶                     (_34._m44>0)

    // ── 噪声贴图控制 ─────────────────────────────────────────────────────────────
    float  windNoiseUVScale;     // 风噪声贴图 UV 缩放（越大风场越细碎）            (_34._m52)
    float  windTimeSpeed;        // 风噪声时间推进速度                              (_34._m49)

    // ── 可选：地面草 UV 相位附加偏移 ──────────────────────────────────────────────
    float  uvPhaseOffset;        // 来自 UV3.y 的每株草相位偏移（非草类设为 0）
};

// 计算最终世界空间风场位移偏移
//
// 返回值直接叠加到顶点世界坐标：
//   float3 windOffset    = FW_Compute(windIn);
//   float3 finalWorldPos = vertexWorldPos + windOffset;
//
// 三层位移叠加顺序（与 shader 一致）：
//   trunkOffset   主干整体弯曲（旋转）
//   branchOffset  枝干横向随机摆动
//   leafOffset    树叶/草尖微颤（球面约束）
float3 FW_Compute(FoliageWindInput i)
{
    [branch]
    if (i.windStrength <= 0.01)
        return float3(0.0, 0.0, 0.0);

    // 主干遮罩：根部区域为 0，不参与旋转
    // 对应 shader: _926 = clamp(_6.w - _34._m43, 0, 1)
    float trunkMask = saturate(i.vcTrunk - i.trunkMaskThreshold);

    // 主干相位遮罩：vcA → [0.5, 1.0]，使枝干摆动随高度递增
    // 对应 shader: _904 = 0.5 * _6.w + 0.5
    float trunkPhaseMask = 0.5 * i.vcTrunk + 0.5;

    // 每棵树空间相位（含可选 UV 相位偏移）
    float treePhase = FW_TreePhase(i.pivotWorld, i.uvPhaseOffset);

    // 主干/枝干层级风噪声采样位置
    float2 noiseWorldXZ = lerp(i.vertexWorld.xz, i.pivotWorld.xz, i.uvPivotBlend);
    float2 windNoiseXY  = FW_SampleWindNoise(
        i.windNoiseTex, i.windNoiseSampler,
        noiseWorldXZ,
        i.windTimeOffset, i.windTimeSpeed, i.windNoiseUVScale
    );

    // ── 主干摆动 ────────────────────────────────────────────────────────────────
    float3 trunkOffset = FW_TrunkSway(
        i.vertexWorld, i.pivotWorld,
        i.windDir,
        i.windStrength, i.windTimeOffset, treePhase,
        i.trunkFrequency, i.trunkAmplitude,
        trunkMask
    );

    bool hasBranchPivot = (length(i.leafPivotWorld - i.vertexWorld) > 0.001);

    // ── 枝干摇摆 ────────────────────────────────────────────────────────────────
    float3 branchOffset = FW_BranchSway(
        i.vertexWorld, i.pivotWorld,
        i.leafPivotWorld, hasBranchPivot,
        i.windDir, windNoiseXY,
        i.windStrength,
        i.windTimeOffset, treePhase, i.trunkFrequency,
        i.windNoiseTex, i.windNoiseSampler,
        i.windTimeSpeed, i.windNoiseUVScale,
        i.vcBranch, i.branchMultiplier,
        trunkPhaseMask
    );

    // ── 树叶颤动（仅当叶片枢轴与顶点存在实际分离时计算）──────────────────────────
    float3 leafOffset = float3(0.0, 0.0, 0.0);
    [branch]
    if (length(i.leafPivotWorld - i.vertexWorld) > 0.001)
    {
        // 树叶噪声采样：leafPivotBlend=1 时锚在叶簇枢轴，整张叶片同相（见 ApplyFoliageTreeWind）
        float2 leafSampleXZ = lerp(i.vertexWorld.xz, i.leafPivotWorld.xz, i.leafPivotBlend);
        float  leafSampleY  = lerp(i.vertexWorld.y,  i.leafPivotWorld.y,  i.leafPivotBlend);

        leafOffset = FW_LeafFlutter(
            i.windNoiseTex, i.windNoiseSampler,
            leafSampleXZ, leafSampleY,
            i.windDir,
            i.windStrength, i.windTimeOffset,
            i.leafFrequency, i.leafAmplitude,
            i.vcLeaf,
            i.vertexWorld, i.leafPivotWorld,
            i.isGroundPlant
        );
    }

    return trunkOffset + branchOffset + leafOffset;
}

#endif // FOLIAGE_WIND_HLSL
