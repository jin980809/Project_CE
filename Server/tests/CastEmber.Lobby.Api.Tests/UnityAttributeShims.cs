// Unity 코드(ResourceCost 등)를 Unity 없이 검사하려고 쓰는 속성 자리만. 동작은 없다.
namespace UnityEngine
{
    [System.AttributeUsage(System.AttributeTargets.Field)]
    internal sealed class SerializeFieldAttribute : System.Attribute { }

    [System.AttributeUsage(System.AttributeTargets.Field)]
    internal sealed class MinAttribute : System.Attribute
    {
        public MinAttribute(float min) { }
    }
}
