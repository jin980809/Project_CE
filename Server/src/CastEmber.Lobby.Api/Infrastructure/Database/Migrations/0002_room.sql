-- 로비 방 목록
-- 실제 게임은 방장 PC(Mirror 호스트)에서 돌고, 이 테이블은 "지금 열려 있는 방"을 알려 주는 게시판 역할만 한다.
-- 방장이 하트비트를 보내지 않으면(게임이 꺼지면) 목록에서 빠진다.
-- TODO(월드 API): 월드 번호, 참여 기록(계정·월드·마지막 플레이 시각)은 월드 테이블을 만들 때 추가한다.

CREATE TABLE room (
  room_id           BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,
  host_account_id   BIGINT UNSIGNED NOT NULL,
  name              VARCHAR(64)  NOT NULL,
  -- 비공개방 비밀번호. 원문은 저장하지 않는다. NULL이면 공개방.
  password_hash     VARCHAR(255) NULL,
  -- 방장 접속 주소. 참가 요청이 성공했을 때만 알려 준다. (목록에는 보이지 않음)
  address           VARCHAR(45)  NOT NULL,
  port              INT          NOT NULL,
  max_players       INT          NOT NULL,
  current_players   INT          NOT NULL,
  days_survived     INT          NOT NULL DEFAULT 0,
  created_at        DATETIME(6)  NOT NULL,
  last_heartbeat_at DATETIME(6)  NOT NULL,
  closed_at         DATETIME(6)  NULL,
  PRIMARY KEY (room_id),
  KEY ix_room_open (closed_at, last_heartbeat_at),
  KEY ix_room_host (host_account_id),
  CONSTRAINT fk_room_host FOREIGN KEY (host_account_id) REFERENCES account (account_id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
