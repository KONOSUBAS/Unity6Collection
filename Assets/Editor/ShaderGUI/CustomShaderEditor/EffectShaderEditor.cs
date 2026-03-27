using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
#if UNITY_6000_0_OR_NEWER
using PropType = UnityEngine.Rendering.ShaderPropertyType;
#else
using PropType = UnityEditor.PropType;
#endif

public class EffectShaderEditor : CustomShaderEditor
{
    public override void AssignNewShaderToMaterial(Material material, Shader oldShader, Shader newShader)
    {
        material.shader = newShader;

        if (material.HasProperty("_DstBlend"))
        {
            if (material.GetInt("_DstBlend") != 1 || material.GetInt("_DstBlend") != 10)
            {
                material.SetInt("_DstBlend", 10);
            }
        }
    }

    public override void ExtraFunction(string flag, MaterialProperty prop, Material material,
        MaterialProperty[] materialProperties, ref bool isSpecial)
    {
        if (!flag.StartsWith("StencilMode") || prop.GetMatPropType() != PropType.Float)
            return;

        MaterialProperty stencil = FindProperty("_Stencil", materialProperties, false);
        MaterialProperty stencilComp = FindProperty("_StencilComp", materialProperties, false);
        MaterialProperty stencilOp = FindProperty("_StencilOp", materialProperties, false);

        if (stencil == null || stencilComp == null || stencilOp == null)
            return;

        float stencilMode = prop.floatValue;

        switch (stencilMode)
        {
            case 0:
                stencil.floatValue = 0;
                stencilComp.floatValue = 0;
                stencilOp.floatValue = 0;
                break;
            case 1:
                stencil.floatValue = 254;
                stencilComp.floatValue = 8;
                stencilOp.floatValue = 2;
                break;
            case 2:
                stencil.floatValue = 254;
                stencilComp.floatValue = 3;//Eq
                stencilOp.floatValue = 0;
                break;
        }
    }
}