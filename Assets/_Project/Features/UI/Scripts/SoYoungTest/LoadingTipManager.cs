using UnityEngine;
using TMPro;

namespace ProjectCE.Features
{
    public class LoadingTipManager : MonoBehaviour
    {
        [Header("연결할 UI 텍스트")]
        public TextMeshProUGUI tipText;

        [Header("랜덤으로 띄울 문구 목록")]
        [TextArea(2, 4)] // 인스펙터 창에서 줄바꿈하며 편하게 입력하기 위한 속성
        public string[] tips;

        void Start()
        {
            // 등록된 문구가 하나라도 있을 때만 실행
            if (tips != null && tips.Length > 0)
            {
                // 0부터 배열 길이 전까지 랜덤한 숫자 뽑기
                int randomIndex = Random.Range(0, tips.Length);

                // 뽑힌 문구를 화면 텍스트에 적용
                tipText.text = tips[randomIndex];
            }
        }
    }
}
