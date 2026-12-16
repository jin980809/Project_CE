'use strict';
// 기획 수치표 업로드 페이지. 시트에서 온 글자는 모두 textContent로만 넣는다.
const $ = id => document.getElementById(id);
const tokenKey = 'ce.tables.token';
let current = null;   // 지금 쓰는 버전 번호
let reviewing = null; // 검토 중인 버전 번호

function el(tag, text, className) {
  const node = document.createElement(tag);
  if (text !== undefined && text !== null) node.textContent = text;
  if (className) node.className = className;
  return node;
}

function show(id, text) {
  $(id).textContent = text || '';
  $(id).hidden = !text;
  if (text) $(id).scrollIntoView({ block: 'nearest' });
}

async function call(path, options = {}) {
  const headers = { ...(options.headers || {}) };
  const token = sessionStorage.getItem(tokenKey);
  if (token) headers.Authorization = 'Bearer ' + token;
  if (options.json !== undefined) {
    headers['Content-Type'] = 'application/json';
    options.body = JSON.stringify(options.json);
  }
  let response;
  try {
    response = await fetch('/api/v1' + path, { ...options, headers });
  } catch {
    throw new Error('서버에 연결하지 못했습니다. 잠시 뒤 다시 해 주세요.');
  }
  if (response.ok) return response;
  const error = await response.json().catch(() => ({}));
  if (response.status === 401 && token) signedOut();
  throw Object.assign(new Error(error.message || `요청이 실패했습니다 (${response.status}).`), { code: error.code });
}

// 버튼을 누른 동안 막고, 실패하면 위쪽에 이유를 보여 준다.
async function run(button, work) {
  show('error'); show('done');
  if (button) button.disabled = true;
  try { await work(); } catch (e) { show('error', e.message); } finally { if (button) button.disabled = false; }
}

function signedOut() {
  sessionStorage.removeItem(tokenKey);
  $('work').hidden = true; $('who').hidden = true; $('review').hidden = true;
  $('login').hidden = false;
}

async function open() {
  const me = await (await call('/me')).json();
  $('whoName').textContent = me.nickname || me.loginId;
  $('who').hidden = false; $('login').hidden = true;
  await refresh();
  $('work').hidden = false;
}

const stateText = { draft: '배포 안 함', current: '지금 사용 중', old: '지난 버전', withdrawn: '내려감' };

async function refresh() {
  const versions = await (await call('/tables/admin/versions')).json();
  current = versions.find(v => v.state === 'current')?.version ?? null;
  $('versions').replaceChildren(...versions.map(v => {
    const row = el('tr');
    row.append(el('td', 'v' + v.version), el('td', stateText[v.state], v.state === 'current' ? 'good' : ''),
      el('td', v.note), el('td', v.uploadedBy),
      el('td', v.publishedAt ? `${new Date(v.publishedAt).toLocaleString('ko-KR')} ${v.publishedBy}` : '-'));
    const actions = el('td');
    if (v.state !== 'current') {
      const compare = el('button', v.state === 'draft' ? '확인·배포' : '되돌리기', 'quiet');
      compare.onclick = () => run(compare, () => review(v.version));
      actions.append(compare);
    }
    const download = el('button', '엑셀 받기', 'quiet');
    download.onclick = () => run(download, () => save(v.version));
    actions.append(download);
    row.append(actions);
    return row;
  }));
  if (!versions.length) {
    const row = el('tr'), cell = el('td', '아직 올린 표가 없습니다.');
    cell.colSpan = 6; row.append(cell); $('versions').append(row);
  }
}

async function save(version) {
  const blob = await (await call(`/tables/admin/versions/${version}/source`)).blob();
  const link = el('a');
  link.href = URL.createObjectURL(blob); link.download = `tables-v${version}.zip`;
  link.click();
  setTimeout(() => URL.revokeObjectURL(link.href), 10000);
}

function list(title, items, className) {
  const ul = el('ul');
  ul.append(...items.map(text => el('li', text, className)));
  return [el('h3', title), ul];
}

const where = i => i.table + (i.row ? ` 시트 ${i.row}행` : '') + (i.column ? ` ${i.column}` : '');
const value = v => v === null ? '(빈 칸)' : v;

function diffNodes(diff) {
  if (!diff) return [el('p', '처음 배포하는 표라서 비교할 이전 버전이 없습니다.')];
  const nodes = [];
  if (diff.removedStructure.length) {
    nodes.push(...list('⚠ 없어지거나 종류가 바뀐 표·열: 지금 나가 있는 빌드는 이 버전을 받지 않고 예전 표를 씁니다. 개발자에게 알려 주세요.', diff.removedStructure, 'bad'));
  }
  if (diff.addedStructure.length) {
    nodes.push(...list('새로 생긴 표·열: 값은 올라가지만, 게임에서 쓰려면 개발자 작업이 필요합니다.', diff.addedStructure));
  }
  nodes.push(el('h3', `바뀐 값 ${diff.totalChanges}개 (v${diff.baseVersion}과 비교)`));
  if (diff.changes.length) {
    const table = el('table'), head = el('tr'), body = el('tbody');
    head.append(...['표', 'ID', '이름', '열', '지금', '바뀐 뒤'].map(t => el('th', t)));
    for (const c of diff.changes) {
      const row = el('tr');
      row.append(el('td', c.table), el('td', c.id), el('td', c.label));
      if (c.kind === 'changed') row.append(el('td', c.column), el('td', value(c.before)), el('td', value(c.after)));
      else {
        const cell = el('td', c.kind === 'added' ? '행 추가' : '행 삭제', c.kind === 'added' ? 'good' : 'bad');
        cell.colSpan = 3; row.append(cell);
      }
      body.append(row);
    }
    const thead = el('thead'); thead.append(head); table.append(thead, body);
    const scroll = el('div', null, 'scroll'); scroll.append(table); nodes.push(scroll);
    if (diff.totalChanges > diff.changes.length) nodes.push(el('p', `나머지 ${diff.totalChanges - diff.changes.length}개는 줄였습니다.`, 'hint'));
  }
  return nodes;
}

function openReview(title, nodes, version) {
  reviewing = version;
  $('reviewTitle').textContent = title;
  $('reviewBody').replaceChildren(...nodes);
  $('publish').hidden = version === null;
  $('publish').textContent = version !== null && current !== null && version < current ? `v${version}으로 되돌리기` : `v${version} 배포`;
  $('review').hidden = false;
  $('review').scrollIntoView({ behavior: 'smooth' });
}

async function review(version) {
  await refresh();
  const diff = await (await call(`/tables/admin/versions/${version}/diff`)).json();
  openReview(`2. v${version} 확인`, diffNodes(diff), version);
}

$('login').onsubmit = e => {
  e.preventDefault();
  run(e.submitter, async () => {
    sessionStorage.removeItem(tokenKey);
    const login = await (await call('/auth/login', { method: 'POST', json: { loginId: $('loginId').value, password: $('password').value } })).json();
    $('password').value = '';
    sessionStorage.setItem(tokenKey, login.token);
    await open();
  });
};

$('logout').onclick = () => run($('logout'), async () => {
  try { await call('/me/logout', { method: 'POST' }); } finally { signedOut(); }
});

$('upload').onsubmit = e => {
  e.preventDefault();
  run(e.submitter, async () => {
    const form = new FormData();
    for (const file of $('files').files) form.append('files', file);
    form.append('note', $('note').value);
    form.append('replaceAll', $('replaceAll').checked);
    const result = await (await call('/tables/admin/versions', { method: 'POST', body: form })).json();
    await refresh();
    const errors = result.issues.filter(i => i.isError).map(i => `${where(i)}: ${i.message}`);
    const warnings = result.issues.filter(i => !i.isError).map(i => `${where(i)}: ${i.message}`);
    const nodes = [el('p', '검사한 파일: ' + result.files.join(', '), 'hint')];
    if (errors.length) nodes.push(...list('고쳐야 할 것', errors, 'bad'));
    else if (!result.unchanged) nodes.push(...diffNodes(result.diff));
    if (warnings.length) {
      const more = el('details');
      more.append(el('summary', `참고할 경고 ${warnings.length}개 (배포는 됩니다)`), ...list('', warnings).slice(1));
      nodes.push(more);
    }
    const title = errors.length ? `오류 ${errors.length}개: 엑셀을 고친 뒤 다시 올려 주세요`
      : result.unchanged ? '지금 쓰는 표와 같습니다. 배포할 것이 없습니다.' : `2. v${result.version} 확인`;
    openReview(title, nodes, result.version);
  });
};

$('publish').onclick = () => run($('publish'), async () => {
  const version = reviewing;
  try {
    await call(`/tables/admin/versions/${version}/publish`, { method: 'POST', json: { expectedCurrent: current } });
  } catch (e) {
    if (e.code === 'TABLES_CHANGED') await review(version);
    throw e;
  }
  $('review').hidden = true; $('upload').reset();
  await refresh();
  show('done', `v${version}을 배포했습니다. 다음에 게임을 켜는 사람부터 적용됩니다.`);
});

if (sessionStorage.getItem(tokenKey)) run(null, open);
