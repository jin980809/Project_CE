#ifndef PROJECTCE_PLANT_SWAY
#define PROJECTCE_PLANT_SWAY

// 플레이어가 지나갈 때 식물이 옆으로 밀렸다가 출렁이며 돌아온다. 값은 Core PlantSway.cs가 매 프레임 전역으로 넘긴다.
// BK 풀·잎 셰이더, 덤불 열매(Hunting/Painted), 흰 테두리(ProjectCE/Outline)가 같이 써서 함께 움직인다.
// 배열 길이는 PlantSway.cs의 MaxSpots와 같아야 한다.
#define CE_SWAY_MAX 24
float4 _CE_SwaySpots[CE_SWAY_MAX];  // xyz 미는 자리(발밑), w 닿는 반지름(m)
float4 _CE_SwayPushes[CE_SWAY_MAX]; // xz 한쪽으로 미는 세기, w 바깥으로 미는 세기(음수면 안쪽)
float4 _CE_SwayBounds;              // 모든 자리를 감싸는 원: xz 가운데, w 반지름
float _CE_SwayCount;

// positionWS: 정점의 월드 자리, pivotY: 식물 뿌리의 월드 높이. 더할 월드 이동량(m)을 돌려준다.
float3 CE_PlantSway(float3 positionWS, float pivotY)
{
    // 뿌리는 땅에 붙어 있고 위로 갈수록 많이 밀린다.
    float lift = positionWS.y - pivotY;
    // 바닷속 해초(뿌리가 해수면 0 아래)는 움직이지 않는다.
    if (_CE_SwayCount < 0.5 || lift <= 0.02 || pivotY < -0.3) return float3(0, 0, 0);
    float2 out2 = positionWS.xz - _CE_SwayBounds.xz;
    if (dot(out2, out2) > _CE_SwayBounds.w * _CE_SwayBounds.w) return float3(0, 0, 0);

    float2 sum = float2(0, 0);
    int count = min((int)_CE_SwayCount, CE_SWAY_MAX);
    [loop]
    for (int i = 0; i < count; i++)
    {
        float4 spot = _CE_SwaySpots[i];
        float3 gap = positionWS - spot.xyz;
        float flatGap = length(gap.xz);
        if (flatGap >= spot.w) continue;
        float4 push = _CE_SwayPushes[i];
        float close = smoothstep(0, 1, 1 - flatGap / spot.w);
        // 몸 높이에 있는 것만 민다. 머리 위 잎이나 한참 아래 비탈의 풀은 그대로.
        close *= smoothstep(-1.2, -0.4, gap.y) * (1 - smoothstep(1.7, 2.5, gap.y));
        sum += (gap.xz / (flatGap + 0.12) * push.w + push.xz) * close;
    }
    float size = length(sum);
    if (size > 1) sum /= size;
    // 키 작은 풀이 제 키보다 멀리 밀려 늘어나 보이지 않게 한다.
    float reach = min(0.45, lift * 0.7);
    return float3(sum.x, -0.35 * dot(sum, sum), sum.y) * reach;
}

#endif
