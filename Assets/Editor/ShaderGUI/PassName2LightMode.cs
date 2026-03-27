using System.Collections.Generic;
using UnityEngine;

namespace Yongshi.Rendering.M03
{
    public static class PassName2LightMode
    {
        public static readonly Dictionary<string, string> LightModeDic = new Dictionary<string, string>();

        static PassName2LightMode()
        {
            LightModeDic.Clear();
            LightModeDic.Add("GFCharFaceShadow", "GFCharFaceShadow");
            LightModeDic.Add("GFHairShadow", "GFCharHairShadow");
            LightModeDic.Add("GFOutline", "GFOutline");
            LightModeDic.Add("GFCharForward", "GFCharForward");
        }

        /// <summary>
        /// 巨坑 passName 关了依然会渲染 但是 material 记录的是passName
        /// 这里没办法用一个映射
        /// 或者 passName 命名与 lightMode 一致
        /// 这是 unity bug 吗？
        /// </summary>
        /// <param name="passName"></param>
        /// <returns></returns>
        public static string Get(string passName)
        {
            if (LightModeDic.TryGetValue(passName, out var lightMode))
                passName = lightMode;
            return passName;
        }
    }
}