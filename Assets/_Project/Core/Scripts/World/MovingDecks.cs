using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 위에 놓인 것을 싣고 움직이는 바닥(뗏목). 연료통처럼 다른 기능의 물건이 뗏목을 몰라도 따라 움직이게 Core에 둔다.
    /// </summary>
    public interface IMovingDeck
    {
        /// <summary>멀티에서 모든 PC가 같은 바닥을 찾는 번호. 혼자거나 아직 번호를 받지 못했으면 0.</summary>
        long DeckId { get; }

        Transform Deck { get; }

        /// <summary>발이나 물건 바닥이 이 바닥 위에 있는지.</summary>
        bool Holds(Vector3 point);
    }

    /// <summary>지금 섬에 있는 움직이는 바닥들.</summary>
    public static class MovingDecks
    {
        private static readonly List<IMovingDeck> Decks = new List<IMovingDeck>();

        public static void Add(IMovingDeck deck)
        {
            if (deck != null && !Decks.Contains(deck)) Decks.Add(deck);
        }

        public static void Remove(IMovingDeck deck) => Decks.Remove(deck);

        /// <summary>point가 놓인 바닥. 없으면 null.</summary>
        public static IMovingDeck Under(Vector3 point)
        {
            foreach (var deck in Decks)
                if (deck.Holds(point)) return deck;
            return null;
        }

        /// <summary>번호로 찾는다. 0이거나 없으면 null.</summary>
        public static IMovingDeck Find(long id)
        {
            if (id == 0) return null;
            foreach (var deck in Decks)
                if (deck.DeckId == id) return deck;
            return null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Decks.Clear();
    }
}
