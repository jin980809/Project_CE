-- 이 섬에서 처음 탈출에 성공한 시각. 섬 목록의 「탈출함」 표시에 쓴다. 아직이면 NULL. (12/22 기획)
-- 저장본을 올릴 때 헤더 X-Escaped로 알려 준다. 한 번 적히면 지워지지 않는다.
ALTER TABLE world
  ADD COLUMN escaped_at DATETIME(6) NULL AFTER days_survived;
