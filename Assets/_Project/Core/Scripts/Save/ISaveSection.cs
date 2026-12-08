using Newtonsoft.Json.Linq;

namespace ProjectCE.Core
{
    /// <summary>
    /// 저장 파일의 한 칸. 기능마다 하나씩 만들어 자기 상태를 저장하고 되살린다.
    /// 방장 PC에서만 불린다. 참가자에게는 기존 스냅숏(SendSnapshot)이 그대로 전한다.
    ///
    /// <code>
    /// public sealed class BuildSaveSection : MonoBehaviour, ISaveSection
    /// {
    ///     public string Id => "build";
    ///     public int Version => 1;
    ///     public int Order => SaveOrder.Build;
    ///     private void OnEnable() => SaveRegistry.Register(this);
    ///     private void OnDisable() => SaveRegistry.Unregister(this);
    ///     public JToken Capture() => JToken.FromObject(new BuildSave { ... });
    ///     public void Restore(JToken data, int version) { ... }
    /// }
    /// </code>
    /// </summary>
    public interface ISaveSection
    {
        /// <summary>저장 파일 안의 칸 이름. 한 번 정하면 바꾸지 않는다. 예: "build", "players".</summary>
        string Id { get; }

        /// <summary>이 칸의 저장 형식 버전. 형식을 바꾸면 1 올리고, Restore에서 옛 버전도 읽는다.</summary>
        int Version { get; }

        /// <summary>되살리는 순서. 작을수록 먼저. <see cref="SaveOrder"/> 값을 쓴다.</summary>
        int Order { get; }

        /// <summary>지금 상태를 JSON으로. seed로 다시 만들 수 있는 것은 빼고 바뀐 것만 담는다. 수치(표 값)는 담지 않는다.</summary>
        JToken Capture();

        /// <summary>
        /// 저장된 상태로 섬을 맞춘다. 지금 상태를 <b>통째로 바꿔야</b> 한다(아침 되감기에서도 불리므로, 저장본에 없는 것은 없앤다).
        /// data가 null이면 이 칸이 저장본에 없다는 뜻(새 기능 추가 등) → seed로 만든 처음 상태로 둔다. 이때 version은 0.
        /// </summary>
        void Restore(JToken data, int version);
    }
}
