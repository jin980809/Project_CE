-- 방장 인터넷 주소(EOS)
-- 방장은 같은 공유기용 IP(address)와 인터넷용 EOS 주소(online_address, "eos:" + ProductUserId 32자)를 같이 올린다.
-- 참가자는 자기 PC가 EOS를 쓸 수 있으면 EOS 주소로, 아니면 IP로 접속한다.
-- 방장이 EOS를 못 쓰면(설정 파일 없음 등) NULL.

ALTER TABLE room
  ADD COLUMN online_address VARCHAR(45) NULL AFTER address;
