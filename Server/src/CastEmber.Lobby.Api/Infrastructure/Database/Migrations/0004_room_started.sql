-- 방 출발 시각
-- 출발한 방도 목록에 남아 중도 참여를 받는다. 목록에서 "대기 중 / 진행 중"을 구분하려고 출발 시각을 남긴다.
-- 방장이 하트비트에 started = true를 실어 보내면 처음 한 번만 기록한다. NULL이면 아직 대기실.

ALTER TABLE room
  ADD COLUMN started_at DATETIME(6) NULL AFTER days_survived;
