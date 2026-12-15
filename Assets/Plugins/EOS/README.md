# Epic Online Services C# SDK

- 버전: EOS-SDK-CSharp v1.20.1.2 (61032899)
- 받는 곳: Epic 개발자 포털 → 제품 → SDK 다운로드 (로그인 필요)
- 넣은 것: `Source/` 전체(C# 바인딩), `Bin/EOSSDK-Win64-Shipping.dll`(윈도우 64비트)만. 다른 플랫폼 바이너리와 디버그 심볼은 뺐습니다.
- 어셈블리: `EOSSDK.asmdef`. 우리 코드는 `ProjectCE.Features.EosNetwork`에서만 참조합니다.
- 키(ProductId 등)는 저장소에 넣지 않고 `Config/eos.secret.json`에 둡니다.
- 업데이트할 때는 이 폴더를 통째로 새 버전으로 바꾸고 위 버전을 고칩니다. SDK 코드는 직접 고치지 않습니다.
