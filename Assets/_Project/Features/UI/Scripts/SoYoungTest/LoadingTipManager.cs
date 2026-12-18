using System.Collections; // 코루틴(IEnumerator) 사용을 위해 필수
using UnityEngine;
using TMPro;

public class LoadingTipManager : MonoBehaviour
{
    [Header("연결할 UI 텍스트")]
    [SerializeField] private TextMeshProUGUI tipText;

    [Header("설정")]
    [SerializeField] private float changeInterval = 3f; // 인스펙터에서 조절 가능한 변경 주기(초)

    [Header("랜덤으로 띄울 문구 목록")]
    [TextArea(2, 4)]
    [SerializeField] private string[] tips;

    private int lastIndex = -1; // 직전에 나온 문구가 연속으로 또 나오는 것을 방지

    void Start()
    {
        if (tips != null && tips.Length > 0)
        {
            // 반복 코루틴 시작
            StartCoroutine(ChangeTipRoutine());
        }
    }

    private IEnumerator ChangeTipRoutine()
    {
        // 로딩 씬이 유지되는 동안 무한 반복
        while (true)
        {
            ShowRandomTip();

            // 설정한 시간(기본 3초)만큼 대기 (타임스케일이 0이어도 작동하도록 Realtime 사용)
            yield return new WaitForSecondsRealtime(changeInterval);
        }
    }

    private void ShowRandomTip()
    {
        int randomIndex = Random.Range(0, tips.Length);

        // 문구가 2개 이상일 때, 방금 떴던 문구와 똑같은 게 뽑히면 다시 뽑기
        if (tips.Length > 1)
        {
            while (randomIndex == lastIndex)
            {
                randomIndex = Random.Range(0, tips.Length);
            }
        }

        lastIndex = randomIndex;
        tipText.text = tips[randomIndex];
    }
}
