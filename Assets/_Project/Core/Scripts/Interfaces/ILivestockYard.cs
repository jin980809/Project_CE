using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 초식동물을 잡고 기르는 곳(12-29). 동물을 가진 사냥(Hunting)이 구현하고, 농사(Farming)의 올가미·안아 들기·내려놓기가 쓴다.
    /// </summary>
    public interface ILivestockYard
    {
        /// <summary>from에서 look 쪽으로 겨눈, 올가미로 잡을 수 있는 야생 동물의 몸. 없으면 null.</summary>
        Transform Aim(Vector3 from, Vector3 look, float reach, out ResourceType kind);

        /// <summary>near에서 reach(m) 안의 가장 가까운 동물의 몸. tame이면 다 자란 가축, 아니면 야생. 없으면 null.</summary>
        Transform Find(Vector3 near, float reach, bool tame, out ResourceType kind);

        /// <summary>방장(혼자): Find로 찾은 동물을 섬에서 거두어 들고 다닐 것(잡은 토끼 등)으로 바꾼다.</summary>
        bool Take(Vector3 near, float reach, bool tame, out ResourceType caught, out Vector3 at);

        /// <summary>near에서 가장 가까운 가축(새끼 포함)의 몸과 지금 사정 한 줄. 없으면 null.</summary>
        Transform About(Vector3 near, float reach, out string status);

        /// <summary>at이 빈틈없이 막힌 우리 안인지.</summary>
        bool InPen(Vector3 at);

        /// <summary>at에 caught(잡은 토끼·닭·사슴)를 내려놓을 수 있는지. 자리가 없거나 마릿수가 찼으면 false와 화면 안내.</summary>
        bool CanRelease(ResourceType caught, Vector3 at, out string reason);

        /// <summary>방장(혼자): at에 내려놓아 가축으로 만든다. 놓을 땅이 없으면 false.</summary>
        bool Release(ResourceType caught, Vector3 at);

        /// <summary>바닥이나 손에 보여 줄, 움직이지 않는 동물 모습. 만들 수 없으면 null.</summary>
        GameObject Figure(ResourceType caught);
    }
}
