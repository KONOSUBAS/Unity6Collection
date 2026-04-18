# Global Wind 3D — 全局体积风场系统使用手册

## 概述

基于 3D 体积纹理（32×16×32）的实时风场模拟系统。通过 Compute Shader 在 GPU 上运行完整的流体模拟管线（注入 → 扩散 → 对流 → 导出），最终输出 `_GlobalWindVolume3D` 全局纹理供植被 Shader 实时采样。

---

## 快速开始

1. 在场景中创建一个空 GameObject，命名为 `GlobalWindManager`
2. 挂载 `GlobalWind3D` 组件
3. 将 `Assets/Shader/GlobalWind/` 下的 5 个 Compute Shader 拖入对应槽位
4. 设置 `Wind Center Transform`（通常绑定到主相机或玩家）
5. 创建一个子物体，挂载 `WindContributorObject` 组件作为风源
6. 在植被材质的 **Wind Settings** 中勾选 **"使用3D全局风场"**

---

## GlobalWind3D 组件参数

### Compute Shaders（必填）

| 槽位 | 对应文件 | 说明 |
|---|---|---|
| csWindInheritance | `WindInheritanceShader.compute` | 体积继承（中心移动时的数据搬迁）|
| csInjectWindDirectionAndIntensity | `WindDirectionAndIntensityInjectionShader.compute` | 风源注入 |
| csWindDiffusion | `WindDiffusionShader.compute` | 扩散平滑 |
| csWindAdvection | `WindAdvectionShader.compute` | 对流传播 |
| csIntToHalfExport | `IntToFloatTexShader.compute` | 格式转换 + 环境风/噪声叠加 |

### Volume Settings（体积设置）

| 参数 | 说明 |
|---|---|
| **Wind Center Transform** | 风场中心跟随的 Transform。风场体积永远以此为中心。通常绑定到相机，确保玩家周围始终有风场覆盖。 |
| **Size Per Voxel** | 每个体素的世界空间尺寸（米）。默认 1.0 意味着风场覆盖 32×16×32 米。设为 2.0 则覆盖 64×32×64 米，但精度减半。 |

### Wind Diffusion（扩散）

控制风速在相邻体素之间的平滑传播，类似热扩散。

| 参数 | 默认值 | 说明 |
|---|---|---|
| **Diffusion Enabled** | true | 是否启用扩散。关闭后风源的影响不会向外蔓延。 |
| **Diffusion Intensity** | 0.5 | 扩散强度。越大风速越快向周围扩散，但过大会导致风场模糊。 |
| **Wind Diffusion Iteration** | 5 | Jacobi 迭代次数。越多越平滑，但 GPU 开销线性增加。建议 3~8。 |

### Wind Advection（对流）

控制风速沿风向的传播（风把自己"吹"向前方）。

| 参数 | 默认值 | 说明 |
|---|---|---|
| **Advection Enabled** | true | 是否启用对流。关闭后风源产生的风不会向下风方向传播。 |
| **Wind Advection Attenuation** | 0.5 | 对流衰减（0.01~0.99）。越大风速在传播过程中衰减越快。 |
| **Wind Advection Intensity** | 1.0 | 对流强度倍率。控制风向前传播的速度。 |

### Ambient Wind（环境风 — 全局基础风）

**这是设置"风向"和"基础风力"的主要参数。**

| 参数 | 说明 |
|---|---|
| **Ambient Wind Direction** | 环境风方向（世界空间 Vector3）。例如 `(1, 0, 0)` 表示从西向东吹，`(0, 0, -1)` 表示从北向南。方向会被自动归一化。 |
| **Ambient Wind Strength** | 环境风强度/速度（m/s）。这就是"基础风力大小"，直接影响植被摆动幅度。**必须 > 0 才有效果。** |
| **Noise Wind Intensity** | DynamicWind 噪声强度。噪声作为 DynamicWind 叠加到 StaticWind 上，提供空间变化的方向扰动和速度波动。值越大局部变化越明显，但全局风向始终由 Ambient Wind 决定。建议 0.3~1.5。 |
| **Noise Wind Scroll Direction** | 噪声滚动方向。控制噪声纹理的滚动方向，影响风的变化感。 |
| **Noise Wind Scroll Speed** | 噪声滚动速度。越快风的变化频率越高。 |
| **Texture Noise** | 是否使用纹理噪声（而非程序化噪声）。勾选后需要提供一张 2D 噪声纹理。 |
| **Noise Position Frequency** | 噪声空间频率 XYZ。值越大噪声越"细碎"，风场变化越频繁。 |

### Debug（调试可视化）

| 参数 | 说明 |
|---|---|
| **Debug 3D Scene** | 勾选后在场景中显示风场箭头可视化。箭头方向 = 风向，箭头大小 = 风速，颜色从绿（弱）到红（强）。 |
| **Debug Skip Step** | 箭头稀疏度（1~8）。1 = 每个体素都画（16384个），2 = 隔1个画（2048个），4 = 隔3个画（256个）。默认 2。 |

---

## WindContributorObject 组件参数（风源）

每个风源有 **形状** 和 **速度计算方式** 两个维度的选择。

### Wind Shape（影响范围形状）

| 形状 | 说明 |
|---|---|
| **Box** | 长方体区域。通过 `Box Extends` 设置局部空间的 XYZ 尺寸。可旋转。 |
| **Sphere** | 球形区域。通过 `Sphere Radius` 设置半径。 |
| **Cylinder** | 圆柱体区域。通过 `Cylinder Extends (R, H)` 设置半径和高度。可旋转。 |

### Velocity Type（风速计算方式）

| 类型 | 说明 | 适用场景 |
|---|---|---|
| **Fixed** | 固定方向和速度的风。`Local Space` 勾选时方向跟随物体旋转。 | 风扇、通风口、持续吹风的区域 |
| **Point** | 从中心点向外（或向内）辐射的风。速度随距离指数衰减 `e^(-decay × d)`。`Max Speed` 可设为负值产生吸引风。 | 爆炸冲击波、吸引/排斥效果 |
| **AxisVortex** | 围绕轴线的涡旋风。速度方向为距轴线的切线方向。 | 龙卷风、旋涡、旋转气流 |

### 常用参数

| 参数 | 说明 |
|---|---|
| **Intensity Multiplier** | 全局强度倍率。 |
| **Size Multiplier** | 全局尺寸倍率。 |
| **Fixed: Local Space** | 转风扇会改变风向）。 |
| **Fixed: Velocity** | 风速向量。方向 = 风向，长度 = 风速。例如 `(5, 0, 0)` = 向 X 正方向吹 5 m/s。 |
| **Point: Max Speed** | 中心点的最大风速。正值外推，负值内吸。 |
| **Point: Distance Decay** | 距离衰减系数。越大，风速下降越快。 |
| **Vortex: Velocity Multiplier** | 涡旋切线速度倍率。正/负值控制旋转方向。 |
| **Vortex: Distance Decay** | 距离轴线的衰减系数。 |

---

## 植被 Shader 侧参数

> **重要**：在材质上勾选"使用3D全局风场"是 GlobalWind3D 组件能影响植被的**前提条件**。
> 如果未勾选，植被只使用材质自身的 `风向 XZ` 和 `风力强度`，GlobalWind3D 组件的所有参数（包括 Ambient Wind）对该材质完全无效。

在 AdvancedTree / AdvancedPlants / AdvancedGrass 材质的 **Wind Settings** 分组中：

| 参数 | 说明 |
|---|---|
| **使用3D全局风场** | **必须勾选**才能让 GlobalWind3D 组件的参数（Ambient Wind、WindContributor 等）生效。勾选后风向和风力从 `_GlobalWindVolume3D` 体积纹理实时采样。 |
| **风向 XZ** | 后备风向（**未勾选**全局风场时使用）。X = 世界 X 轴分量，Y = 世界 Z 轴分量。 |
| **风力强度** | 后备风力（**未勾选**全局风场时使用）。 |
| **风速（时间缩放）** | 运动时间系数。影响摆动频率，与风场无关。 |
| **风噪声UV缩放** | 2D 噪声纹理的采样密度。影响枝叶运动的随机细节。 |
| **主干摆动频率/幅度** | 树木主干的摆动参数（仅 Tree）。 |
| **枝干摆动幅度** | 树枝的二级运动幅度（仅 Tree）。 |
| **叶片颤动频率/幅度** | 树叶的三级运动参数（仅 Tree）。 |
| **振荡幅度** | 草的动态摇摆幅度（仅 Grass/Plants）。 |
| **偏置幅度** | 草的静态风压弯曲幅度（仅 Grass/Plants）。 |

---

## 架构说明

### 数据流

```
WindContributorObject(s) ──注入──► int32 体积纹理(6个, ping-pong)
                                       │
                                   扩散(Jacobi)
                                       │
                                   对流(前向+后向)
                                       │
                                   导出 + 噪声 (DynamicWind)
                                       │
                                       ▼
                               _GlobalWindVolume3D (ARGBHalf)
                                  .xyz = DynamicWind 速度向量
                                  .w   = DynamicWind 速度大小
                                       │
                            ┌──── 采样时合并 ────┐
                            │                    │
                      _StaticWind           Volume[pos]
                     (Ambient Wind)        (DynamicWind)
                            │                    │
                            └──── 矢量相加 ──────┘
                                       │
                       SampleWind = StaticWind + DynamicWind
                                       │
                    ┌──────────────────┼──────────────────┐
                    ▼                  ▼                  ▼
              AdvancedTree      AdvancedPlants      AdvancedGrass
           (FoliageWind.hlsl)  (FoliageWind.hlsl)  (FoliageWind.hlsl)
              主干/枝/叶            草地弯曲            草地弯曲
```

### 关键设计（God of War GDC 架构）

```
SampleWind(object) = StaticWind + DynamicWind[object.position]
```

- **StaticWind**（Ambient Wind）= 全局恒定风，不写入体积，在采样端叠加。保证基础风向始终稳定。
- **DynamicWind**（体积纹理）= WindContributor 局部风源 + 3D 噪声扰动。存入体积纹理，提供空间变化。
- **噪声只影响 DynamicWind**，不会覆盖 StaticWind 的方向。噪声强度越大，局部方向扰动越明显，但全局风向始终由 Ambient Wind 决定。
- **微观运动**（枝叶颤动、噪声细节）仍由材质参数 + 2D 噪声纹理驱动。
- 体积分辨率 32×16×32 = 16K 体素，每帧 5 个 Compute Shader dispatch，性能开销较小。
- 使用 int32 纹理做原子加法避免竞态，最终导出为 half4 供采样。

---

## 常见调参场景

### "我想要持续的东风"
→ `Ambient Wind Direction` 设为 `(1, 0, 0)`，`Ambient Wind Strength` 设为 3
→ **确保材质上"使用3D全局风场"已勾选**

### "我想要阵风效果"
→ `Ambient Wind Strength` 设为基础值（如 2），`Noise Wind Intensity` 设为 0.5~1.5（噪声为 DynamicWind，会在 Ambient 基础上叠加方向扰动），`Noise Scroll Speed` 设为 0.5~1

### "我想要爆炸冲击波"
→ 创建 WindContributorObject，Shape = Sphere，Velocity = Point，Max Speed = 20，Distance Decay = 0.5，Radius 设为爆炸范围

### "龙卷风效果"
→ 创建 WindContributorObject，Shape = Cylinder，Velocity = AxisVortex，Axis Direction = (0,1,0)，Velocity Multiplier = 10

### "角色跑动带动草"
→ 在角色身上挂 WindContributorObject，Shape = Sphere，Velocity = Point（负值内吸或正值外推），Radius 小（1~2m），Max Speed 低（2~3）
