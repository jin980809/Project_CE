-- 월드(섬)와 클라우드 저장본, 참여 기록
-- 게임 진행 상태(플레이어 장비·가방·스탯 포함)는 방장 PC가 만든 저장 파일 안에 있다.
-- 서버는 저장 파일을 디스크(saves/{worldId}/...)에 그대로 보관하고, DB에는 "몇 번 저장인지" 같은 정보만 둔다.
-- TODO(맵 생성): 맵 번호·시드는 기획 논의가 끝나면 world에 추가한다.

CREATE TABLE world (
  world_id         BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,
  owner_account_id BIGINT UNSIGNED NOT NULL,
  name             VARCHAR(64)  NOT NULL,
  -- 버틴 일수. 클라우드에 올린 마지막 저장본 기준이다.
  days_survived    INT          NOT NULL DEFAULT 0,
  created_at       DATETIME(6)  NOT NULL,
  PRIMARY KEY (world_id),
  KEY ix_world_owner (owner_account_id),
  CONSTRAINT fk_world_owner FOREIGN KEY (owner_account_id) REFERENCES account (account_id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- 월드마다 저장본 2칸: latest(가장 최근), morning(그날 아침, 전원 기절 시 롤백용).
-- 파일 내용은 디스크에 있고 여기에는 파일 정보만 둔다.
CREATE TABLE world_save (
  world_id      BIGINT UNSIGNED NOT NULL,
  slot          VARCHAR(16)  NOT NULL COMMENT 'latest | morning',
  -- 저장 번호. 계속 올라가기만 한다. (롤백해도 새 번호로 저장)
  save_index    BIGINT       NOT NULL,
  size_bytes    BIGINT       NOT NULL,
  -- 받은 파일의 SHA-256 (소문자 16진수). 내려받은 클라이언트가 파일이 온전한지 확인한다.
  sha256        CHAR(64)     NOT NULL,
  days_survived INT          NOT NULL,
  saved_at      DATETIME(6)  NOT NULL,
  PRIMARY KEY (world_id, slot),
  CONSTRAINT fk_world_save_world FOREIGN KEY (world_id) REFERENCES world (world_id) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- 참여 기록: 이 계정이 이 월드에서 플레이한 적이 있는지와 마지막 플레이 시각. 방 목록 표시·정렬에 쓴다.
CREATE TABLE world_participant (
  world_id        BIGINT UNSIGNED NOT NULL,
  account_id      BIGINT UNSIGNED NOT NULL,
  first_played_at DATETIME(6) NOT NULL,
  last_played_at  DATETIME(6) NOT NULL,
  PRIMARY KEY (world_id, account_id),
  KEY ix_world_participant_account (account_id),
  CONSTRAINT fk_world_participant_world FOREIGN KEY (world_id) REFERENCES world (world_id) ON DELETE CASCADE,
  CONSTRAINT fk_world_participant_account FOREIGN KEY (account_id) REFERENCES account (account_id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- 방이 어느 월드를 열었는지. 월드를 지우면 방 기록은 남기고 연결만 끊는다.
ALTER TABLE room
  ADD COLUMN world_id BIGINT UNSIGNED NULL AFTER host_account_id,
  ADD KEY ix_room_world (world_id),
  ADD CONSTRAINT fk_room_world FOREIGN KEY (world_id) REFERENCES world (world_id) ON DELETE SET NULL;
