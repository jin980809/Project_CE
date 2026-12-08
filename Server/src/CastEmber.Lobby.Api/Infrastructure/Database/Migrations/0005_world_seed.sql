-- 섬 시드와 생성기 버전 (12/07~12/08 합의)
-- 시드: 월드를 만들 때 서버가 정한다. 방장·참가자 모두 이 시드로 같은 기본 섬을 만든다.
-- 생성기 버전: 마지막으로 올린 저장본이 어느 생성 규칙(IslandMapGenerator.GenVersion)으로 만든 섬인지.
--   저장본을 올릴 때(X-Gen-Version 헤더) 갱신한다. 0이면 아직 저장본이 없다.
--   클라이언트는 자기 생성기 버전과 다르면 그 월드를 열지 않는다. (기본 섬이 달라져 저장 상태가 어긋나므로)
-- 이 변경 전에 만든 월드는 시드가 0이다. (개발 중 데이터뿐)

ALTER TABLE world
  ADD COLUMN seed        BIGINT NOT NULL DEFAULT 0 AFTER name,
  ADD COLUMN gen_version INT    NOT NULL DEFAULT 0 AFTER seed;
