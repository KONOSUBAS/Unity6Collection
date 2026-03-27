using UnityEditor;
using UnityEngine.Rendering;

namespace UnityEditor
{
	/// <summary>
	/// 兼容旧代码中的 MaterialProperty.GetMatPropType() 扩展（Unity 现用 <see cref="MaterialProperty.type"/>）。
	/// </summary>
	public static class MaterialPropertyMatPropTypeExtensions
	{
		public static ShaderPropertyType GetMatPropType(this MaterialProperty prop)
		{
			return prop.propertyType;
		}
	}
}
