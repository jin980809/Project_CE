using ProjectCE.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Dock
{
    /// <summary>
    /// 선착장 집 안 서쪽 문 위에 걸린 섬 지도 액자. 빈 종이 위에 내가 밝힌 곳만 겹쳐 보인다(예전 대기실 화면의 지도와 같은 그림).
    /// 지도는 사람마다 달라서 각자 자기 것만 본다. 선착장 씬만 따로 Play하면 빈 종이로 둔다.
    /// </summary>
    public sealed class DockMapFrame : MonoBehaviour
    {
        [Tooltip("밝힌 곳을 그릴 정사각형 칸(빈 종이 위)")]
        [SerializeField] private RawImage _revealed;
        [Tooltip("처음 가는 섬일 때 보이는 자물쇠")]
        [SerializeField] private GameObject _lock;
        [SerializeField] private Text _status;

        private void Update()
        {
            var room = DockLobby.Room;
            var picture = room?.MapPicture;
            if (_revealed.texture != picture) _revealed.texture = picture;
            // 방을 나가며 그림이 먼저 지워질 수 있어 매번 있는지 본다.
            _revealed.enabled = picture != null;
            bool fresh = room != null && room.MapNew;
            if (_lock.activeSelf != fresh) _lock.SetActive(fresh);
            _status.enabled = room != null && room.MapLoading;
        }
    }
}
