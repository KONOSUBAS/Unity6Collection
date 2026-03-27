using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_6000_0_OR_NEWER
using PropType = UnityEngine.Rendering.ShaderPropertyType;
#else
using PropType = UnityEditor.PropType;
#endif

public class EffectSimpltLitShaderEditor : CustomShaderEditor
{
    public override void ExtraFunction(string flag, MaterialProperty prop, Material material,
        MaterialProperty[] materialProperties, ref bool isSpecial)
    {
        if (!flag.StartsWith("AlphaMode") || prop.GetMatPropType() != PropType.Float)
            return;

        MaterialProperty srcBlend = FindProperty("_SrcBlend", materialProperties, false);
        MaterialProperty dstBlend = FindProperty("_DstBlend", materialProperties, false);
        MaterialProperty zWrite = FindProperty("_ZWrite", materialProperties, false);

        if (srcBlend == null || dstBlend == null || zWrite == null)
            return;

        float blendMode = prop.floatValue;

        switch (blendMode)
        {
            default:
                srcBlend.floatValue = (float)BlendMode.One;
                dstBlend.floatValue = (float)BlendMode.Zero;
                zWrite.floatValue = 1;
                material.SetShaderPassEnabled("DepthOnly", true);
                material.SetShaderPassEnabled("DepthNormals", true);
                material.SetShaderPassEnabled("ShadowCaster", true);
                material.renderQueue = 2000;
                break;
            case 1:
                srcBlend.floatValue = (float)BlendMode.SrcAlpha;
                dstBlend.floatValue = (float)BlendMode.OneMinusSrcAlpha;
                zWrite.floatValue = 0;
                material.SetShaderPassEnabled("DepthOnly", false);
                material.SetShaderPassEnabled("DepthNormals", false);
                material.SetShaderPassEnabled("ShadowCaster", false);
                material.renderQueue = 3000;
                break;
        }
    }
}
