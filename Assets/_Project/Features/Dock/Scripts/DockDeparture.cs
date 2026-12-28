using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Shared.UI;
using UnityEngine;

namespace ProjectCE.Features.Dock
{
    /// <summary>
    /// 출발 장면(기획 배치도 12번): 모두 비행기에 탄 것으로 보고 캐릭터를 숨긴 뒤, 비행기가 동쪽 바다로 돌아 물 위를 달려 떠오른다.
    /// PC마다 따로 보여 준다. 끝나면 아웃게임(OutgameFlow)이 로딩 화면을 띄우고 섬으로 넘어간다.
    /// </summary>
    public sealed class DockDeparture : MonoBehaviour
    {
        // 물러나며 돌기 → 달리기 → 뜨기(초, 장면 시작 기준). 부두가 바로 앞이라 먼저 동쪽으로 돌아야 한다.
        private const float TurnFrom = .8f, TurnTo = 3f, LiftFrom = 5.2f, FadeSeconds = .7f;
        private const float DriftEast = 6f, Acceleration = 6f, ClimbRate = 1.6f, NoseUp = 11f;
        // 프로펠러 축 높이(비행기 기준, m)와 가장 빠를 때 도는 속도(도/초).
        private const float PropellerHeight = 1.88f, PropellerSpeed = 1500f;
        // 비행기가 지나는 길의 부표를 치우는 폭(m).
        private const float LaneHalf = 4f;
        // 카메라 자리(선착장 기준). 남서쪽 물 위에서 떠나는 비행기를 따라 본다.
        private static readonly Vector3 CameraSpot = new Vector3(15f, 4.2f, -17f);

        [SerializeField] private DockWalker _walker;
        [SerializeField] private Camera _view;
        [SerializeField] private Transform _plane;
        [SerializeField] private Transform _captain;

        private readonly List<Transform> _blades = new List<Transform>();
        private bool _begun;
        private float _time;
        private Vector3 _from;
        private Quaternion _facing;

        private static bool Wanted => DockLobby.Room != null && DockLobby.Room.Departing;

        private void LateUpdate()
        {
            if (!_begun)
            {
                if (!Wanted || _plane == null || _view == null) return;
                Begin();
            }

            _time += Time.unscaledDeltaTime;
            Fly(Time.unscaledDeltaTime);
            var target = _plane.position + Vector3.up * 2f;
            _view.transform.position = transform.TransformPoint(CameraSpot);
            _view.transform.rotation = Quaternion.LookRotation(target - _view.transform.position);
        }

        private void Begin()
        {
            _begun = true;
            _from = _plane.localPosition;
            _facing = _plane.localRotation;
            // 내 캐릭터가 꺼지면 카메라도 놓아준다.
            if (_walker != null) _walker.gameObject.SetActive(false);
            if (_captain != null) _captain.gameObject.SetActive(false);
            if (TryGetComponent(out DockCrew crew)) crew.enabled = false;
            if (TryGetComponent(out DockPractice practice)) practice.enabled = false;
            foreach (var remote in GetComponentsInChildren<DockRemote>()) remote.gameObject.SetActive(false);
            foreach (var part in _plane.GetComponentsInChildren<Collider>()) part.enabled = false;
            foreach (var part in _plane.GetComponentsInChildren<Transform>())
                if (part.name.Contains("propeller blade")) _blades.Add(part);
            foreach (Transform prop in _plane.parent)
                if (prop.name.StartsWith("CE_Dock_Buoy", System.StringComparison.Ordinal) && prop.localPosition.x > _from.x
                    && Mathf.Abs(prop.localPosition.z - _from.z) < LaneHalf) prop.gameObject.SetActive(false);
        }

        private void Fly(float dt)
        {
            float turn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(TurnFrom, TurnTo, _time));
            float run = Mathf.Max(0f, _time - TurnTo), air = Mathf.Max(0f, _time - LiftFrom);
            float east = DriftEast * turn + Acceleration * .5f * run * run;
            float pitch = NoseUp * Mathf.SmoothStep(0f, 1f, air / 1.2f);
            _plane.localPosition = _from + new Vector3(east, ClimbRate * air * air, 0f);
            _plane.localRotation = Quaternion.Euler(-pitch, 90f * turn, 0f) * _facing;

            float spin = PropellerSpeed * Mathf.Clamp01(_time / 1.5f) * dt;
            var hub = _plane.TransformPoint(0f, PropellerHeight, 0f);
            foreach (var blade in _blades) blade.RotateAround(hub, _plane.forward, spin);
        }

        private void OnGUI()
        {
            if (!_begun || !Wanted || Event.current.type != EventType.Repaint) return;
            GameUi.Prompt(new Vector2(Screen.width * .5f, Screen.height - 60f * GameUi.Scale), "비행기를 타고 섬으로 떠나요", 16f);
            float dark = Mathf.InverseLerp(DockLobby.DepartSeconds - FadeSeconds, DockLobby.DepartSeconds, _time);
            if (dark > 0f) GameUi.Solid(new Rect(0f, 0f, Screen.width, Screen.height), new Color(.05f, .035f, .025f, dark));
        }
    }
}
