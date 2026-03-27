// ==========================================
// 工具函数：构建绕任意轴旋转的 3x3 矩阵
// 参数 angle: 旋转角度 (弧度)
// 参数 axis: 旋转轴 (必须是归一化的向量)
// ==========================================
float3x3 AngleAxis3x3(float angle, float3 axis) {
    float s = sin(angle);
    float c = cos(angle);
    float t = 1.0 - c;
    
    float x = axis.x;
    float y = axis.y;
    float z = axis.z;
    
    return float3x3(
        t * x * x + c,      t * x * y - s * z,  t * x * z + s * y,
        t * x * y + s * z,  t * y * y + c,      t * y * z - s * x,
        t * x * z - s * y,  t * y * z + s * x,  t * z * z + c
    );
}

// ==========================================
float CalculateWindPhase(float3 worldPos) {
    return dot(worldPos, float3(0.08, -0.03, 0.08)) * 6.283185; 
}
// ==========================================
float3 CalculateVegetationWind(
    float3 worldPos,          // 顶点的原始世界坐标
    float3 pivotPos,          // 植被对象的世界坐标中心点 (树根)
    float4 vertexColor,       // 顶点色控制遮罩 (x:未使用, y:距树枝, z:距树干, w:距地面)
    float3 windDirection,     // 风向 (必须归一化)
    float windSpeed,        // 风速
    float time,             // 全局时间
    float2 windNoise   // 从风噪贴图采样的阵风强度 (0.0 ~ 1.0)
) {
    // 1. 解析顶点颜色 Mask 语义
    float distToBranch = vertexColor.y; // 叶片翻滚权重
    float distToTrunk  = vertexColor.z; // 树枝摇摆权重
    float distToGround = vertexColor.w; // 树干弯曲权重

    float3 relativePos = worldPos - pivotPos;
    float trunkWeight = saturate(distToGround - _WindThreshold);
    
    float treePhase = (dot(pivotPos, float3(0.08, -0.03, 0.08)) + _PhaseOffset) * 3.1415926 * 2 ;
    
    float bendAngle = radians( (sin(time * _WindFrequence + treePhase) * _WindPower + baseWind) * trunkWeight );
    float3 rotAxis = normalize(float3(_WindDir.z, 0.0, -_WindDir.x));
    float3x3 rotationMatrix = AngleAxis3x3(bendAngle, rotAxis);
    float3 trunkOffset = mul(rotationMatrix , relativePos ) - relativePos;
    
    float3 offset = trunkOffset;
    // 如果存在树叶的控制数据
    // #ifdef _FLUTTER
    {
        // 利用 vec4(1.0, 0.5, 0.25, 0.125) 作为频率倍数，生成四个不同频率的正弦波并叠加 (类似 fBm 分形布朗运动)
        // 注意这里的 _6.z，这是顶点色里的另一个通道（比如 Blue），专门用来刷树叶的边缘抖动权重
        float leafWeight = useLinear ? distToTrunk : (distToTrunk * distToTrunk); 
        float3 flutterOffset = windDirection * (dot(sin(_FlutterFrequence * time + windNoise), _FlutterAmplitudes) * leafWeight * _WindPower);
    
        // 叠加树干弯曲和树叶抖动的位移，并对向量长度进行重归一化保护，防止树叶被拉伸变形
        offset += flutterOffset; 
    }
    // #endif
    
    float branchWeight = distToBranch * distToBranch;
    float3 branchDisplacement = windDirection * (windNoise * branchWeight * _BranchWindPower);
    offset += branchDisplacement;
    
    
    // 2. 基础物理参数初始化
    float phase = CalculateWindPhase(pivotPos); // 使用树根坐标确保整棵树的相位基准一致
    float3 localPos = worldPos - pivotPos;        // 顶点相对于树根的局部坐标
    float3 finalOffset = (0.0);               // 最终累加的位移偏移量
    
    // ========================================================
    // Layer 1: 树叶翻滚与高频颤动 (Leaf Tumble & Flutter)
    // 依赖: distToBranch (离枝干越远，翻滚越厉害)
    // ========================================================
    if (distToBranch > 0.01) {
        // 计算树叶的旋转角度: 结合时间、风速、阵风强度和距离权重
        // 使用较高频的 sin 模拟树叶的快速抖动
        float tumbleAngle = sin(time * windSpeed * 2.0 + phase) * distToBranch * windparm.x * 0.5;
        
        // 旋转轴: 通常是风向的垂直方向 (这里简单假设 UP 为 y 轴)
        float3 tumbleAxis = normalize(cross(float3(0.0, 1.0, 0.0), windDirection)); 
        
        // 生成旋转矩阵并应用
        float3x3 tumbleMatrix = AngleAxis3x3(tumbleAngle, tumbleAxis);
        
        // 叶片的偏移 = (旋转后的局部坐标) - (原本的局部坐标)
        float3 tumbleOffset = mul(tumbleMatrix , localPos) - localPos;
        finalOffset += tumbleOffset;
    }

    // ========================================================
    // Layer 2: 树枝中频摇摆 (Branch Bending)
    // 依赖: distToTrunk (离树干越远，随风摇摆幅度越大)
    // ========================================================
    if (distToTrunk > 0.01) {
        // 树枝的摇摆频率较低，且受阵风影响明显
        float branchBending = sin(time * windSpeed * 0.8 + phase) * distToTrunk * windparm.x * 0.3;
        
        // 树枝除了顺风摇摆，还会因为重力有轻微的上下起伏
        float3 branchMoveDir = normalize(windDirection + float3(0.0, -0.2, 0.0)); 
        float3 branchOffset = branchMoveDir * branchBending;
        
        finalOffset += branchOffset;
    }

    // ========================================================
    // Layer 3: 树干/全局低频弯曲 (Global Trunk Bending)
    // 依赖: distToGround (越高的地方，被风推开得越远)
    // ========================================================
    if (distToGround > 0.01) {
        // 树干弯曲通常是非线性的（二次方），底部很硬，顶部最软
        float heightMask = distToGround * distToGround; 
        
        // 全局推力相对缓慢，是一股持续的力
        float globalPush = (sin(time * windSpeed * 0.3 + phase) * 0.5 + 0.5) * windparm.x;
        
        // 沿风向推挤
        float3 trunkOffset = windDirection * (heightMask * globalPush * 0.5);
        finalOffset += trunkOffset;
    }

    // 3. 返回被风吹拂后的新世界坐标
    return worldPos + finalOffset;
}