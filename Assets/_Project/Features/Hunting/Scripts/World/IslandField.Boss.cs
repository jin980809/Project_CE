using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 늑대 굴 우두머리(보스) 체력 바(12-17 사용자 요청). 내 생존자가 굴 범위에 들어서면 화면 위에 자동으로 띄운다.
    // 체력은 방장이 정하고(GimmickKeys.WolfAlphaHurt, 잃은 %) 참가자 화면은 그 값을 그린다.
    public sealed partial class IslandField
    {
        // 굴(안의 연료통 자리)에서 이만큼(m) 안이면 굴 범위. 굴 도입 연출(60m)과 맞춘다.
        const float BossBarRange = 60f;
        // 굴 자리를 모를 때는 우두머리에게서 이만큼 안이면 띄운다.
        const float BossBarNear = 30f;
        const string BossName = "늑대 굴 우두머리";

        // 굴에서 이만큼(m) 안에 들어온 사람은 우두머리가 스스로 쫓는다(굴에서 가장 가까운 사람). GuardRange 안이면 그 사람만 노린다(12-17 사용자).
        // 쫓는 범위는 12-17 사용자 요청으로 30 → 45m.
        const float BossChaseRange = 45f, BossGuardRange = 10f;
        // 공격·스킬은 우두머리에게서 BossEngage(m) 안의 사람 중 둘레 BossCrowd(m) 안에 사람이 가장 많은 쪽으로 쓴다.
        const float BossEngage = 22f, BossCrowd = 5f;

        Vector3? bossDen;
        GUIStyle bossTitle;

        internal FieldWolf LiveAlpha()
        {
            foreach (var w in wolves)
                if (w.Alpha && !w.Dead) return w;
            return null;
        }

        // 굴 안 연료통이 처음 놓인 자리. 통을 들고 나가도 굴은 그대로라 처음 본 자리를 기억한다.
        bool TryBossDen(out Vector3 den)
        {
            if (bossDen == null)
                foreach (var can in EscapeSites.FuelCans)
                    if (can.Site == FuelSite.WolfHabitat && can.Prop != null)
                    {
                        bossDen = can.Prop.transform.position;
                        break;
                    }
            den = bossDen ?? default;
            return bossDen != null;
        }

        // 방장: 굴 우두머리가 노릴 사람. 굴 BossChaseRange 안에 아무도 없으면 false(평소처럼 굴 앞을 지킴).
        // 1) 굴 BossGuardRange 안에 들어온 사람이 있으면 그중 굴에 가장 가까운 사람에게 공격·스킬을 쓴다.
        // 2) 아니면 우두머리 가까이(BossEngage) 사람이 몰려 있는 쪽에 쓴다. 3) 가까이 아무도 없으면 굴에 가장 가까운 사람을 쫓는다.
        bool BossTarget(FieldWolf boss, out Vector3 target, out bool running)
        {
            target = default;
            running = false;
            if (!TryBossDen(out var den)) return false;
            bossCandidates.Clear();
            if (Health.Alive) bossCandidates.Add(_player.position);
            foreach (var p in peers)
                if (!p.Down) bossCandidates.Add(p.Position);
            float chase2 = BossChaseRange * BossChaseRange, guard2 = BossGuardRange * BossGuardRange, engage2 = BossEngage * BossEngage;
            int nearest = -1;
            float best = float.MaxValue;
            for (int i = 0; i < bossCandidates.Count; i++)
            {
                float g = FlatGap(bossCandidates[i], den);
                if (g < best) { best = g; nearest = i; }
            }
            if (nearest < 0 || best > chase2) return false;
            int pick = nearest;
            if (best > guard2)
            {
                // 몰려 있는 쪽: 둘레에 사람이 가장 많은 사람. 같으면 굴에 가장 가까운 사람을 그대로 둔다(그 사람이 가까이 있을 때).
                int most = 0;
                var from = boss.Body.position;
                for (int i = 0; i < bossCandidates.Count; i++)
                {
                    if (FlatGap(bossCandidates[i], from) > engage2) continue;
                    int crowd = 0;
                    foreach (var other in bossCandidates)
                        if (FlatGap(other, bossCandidates[i]) <= BossCrowd * BossCrowd) crowd++;
                    bool better = crowd > most || crowd == most && i == nearest;
                    if (!better) continue;
                    most = crowd;
                    pick = i;
                }
            }
            target = bossCandidates[pick];
            running = pick == 0 && Health.Alive && playerRunning;
            return true;
        }

        readonly System.Collections.Generic.List<Vector3> bossCandidates = new System.Collections.Generic.List<Vector3>();

        // 굴 도입 연출이 시작되면(내 PC) 굴 안에 숨어 있던 우두머리가 입구로 걸어 나온다. 동물은 방장이 움직이므로 방장·혼자일 때만.
        void OnIntroStarted(string key)
        {
            if (key != "wolfden" || RemoteWildlife) return;
            var boss = LiveAlpha();
            if (boss != null && boss.Lurking) boss.Emerge(false);
        }

        // 연출이 비출 대상(Core GimmickCutscene.Subject): 늑대 굴 우두머리 자리.
        Vector3? CutsceneSubject(string key)
        {
            if (key != "wolfden.boss") return null;
            var boss = LiveAlpha();
            return boss != null ? boss.Body.position : (Vector3?)null;
        }

        // 방장: 우두머리를 굴 안 통 자리에 둔다. 밖으로 나오면 입구(gate) 둘레 roam 안을 지킨다.
        internal bool SpawnAlphaInDen(Vector3 gate, float roam)
        {
            if (!TryBossDen(out var inside)) return false;
            var pack = new WolfPack(gate, roam) { Resident = true };
            var face = gate - inside; face.y = 0;
            var wolf = AddWolfAt(inside, face.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(face) : Quaternion.identity);
            wolf.Pack = pack;
            pack.Members.Add(wolf);
            wolf.MakeAlpha(AlphaModel());
            GimmickStates.Set(GimmickKeys.WolfAlphaHurt, 0);
            // 혼자 플레이는 번호가 0이라 알릴 것이 없다.
            if (wolf.NetId != 0) GimmickStates.Set(GimmickKeys.WolfAlphaId, (int)wolf.NetId);
            wolf.Lurk(gate);
            wolf.ScaleBossHealth(1 + peers.Count);
            return true;
        }

        // 방장: 우두머리 체력을 참가자에게 알린다(바뀔 때만 보냄).
        void TickBossHealth()
        {
            if (RemoteWildlife) return;
            var boss = LiveAlpha();
            if (boss == null) return;
            GimmickStates.Set(GimmickKeys.WolfAlphaHurt, Mathf.RoundToInt((1 - boss.HealthShare) * 100));
        }

        void DrawBossBar()
        {
            if (_player == null) return;
            var boss = LiveAlpha();
            if (boss == null) return;
            bool near = TryBossDen(out var den)
                ? FlatGap(_player.position, den) < BossBarRange * BossBarRange
                : FlatGap(_player.position, boss.Body.position) < BossBarNear * BossBarNear;
            if (!near) return;
            float fill = RemoteWildlife ? 1 - GimmickStates.Get(GimmickKeys.WolfAlphaHurt) / 100f : boss.HealthShare;
            fill = Mathf.Clamp01(fill);

            float unit = Mathf.Max(1, Screen.height / 720f);
            float width = 420 * unit, height = 14 * unit;
            var bar = new Rect((Screen.width - width) * .5f, 44 * unit, width, height);
            if (bossTitle == null)
                bossTitle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.LowerCenter, font = ProjectCE.Shared.UI.GameUi.BoldFont };
            bossTitle.fontSize = Mathf.RoundToInt(15 * unit);
            var before = GUI.color;
            GUI.color = new Color(0, 0, 0, .6f);
            GUI.Label(new Rect(bar.x + unit, bar.y - 24 * unit + unit, bar.width, 22 * unit), BossName, bossTitle);
            GUI.color = Color.white;
            GUI.Label(new Rect(bar.x, bar.y - 24 * unit, bar.width, 22 * unit), BossName, bossTitle);
            // 테두리·바탕·남은 체력.
            GUI.color = new Color(0, 0, 0, .75f);
            GUI.DrawTexture(new Rect(bar.x - 2 * unit, bar.y - 2 * unit, bar.width + 4 * unit, bar.height + 4 * unit), Texture2D.whiteTexture);
            GUI.color = new Color(.25f, .05f, .05f, .9f);
            GUI.DrawTexture(bar, Texture2D.whiteTexture);
            GUI.color = new Color(.85f, .15f, .12f, 1f);
            GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * fill, bar.height), Texture2D.whiteTexture);
            GUI.color = before;
        }
    }
}
