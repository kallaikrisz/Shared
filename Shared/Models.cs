using System.Text.Json.Serialization;

namespace Shared;

// Kártya színek
public enum Suit { Hearts, Diamonds, Clubs, Spades }

// A Blackjack rangok: 2–10 a saját értékük, J/Q/K = 10, A = 11 (később 1-re csökkentjük, ha kell)
public enum Rank
{
    Two = 2,
    Three = 3,
    Four = 4,
    Five = 5,
    Six = 6,
    Seven = 7,
    Eight = 8,
    Nine = 9,
    Ten = 10,
    Jack = 10,
    Queen = 10,
    King = 10,
    Ace = 11
}

public record Card(Suit Suit, Rank Rank)
{
    public override string ToString() => $"{Rank}-{Suit}";
}

public enum PlayerStatus { Waiting, Playing, Stand, Bust, Result }

// A kliens felé küldött „lecsupaszított” játékos-állapot
public record PlayerDto(
    string Id,
    string Name,
    List<Card> Cards,
    int Score,
    PlayerStatus Status
);

// A dealer kliensoldali reprezentációja
public record DealerDto(
    List<Card> Cards,
    int Score,
    bool Reveal // true = minden lap látszik (kör végén)
);

// A játék fázisai
public enum GamePhase { Lobby, Dealing, Playing, DealerTurn, Finished }

// A teljes játékállapot, amit a szerver broadcastol
public record GameStateDto(
    List<PlayerDto> Players,
    DealerDto Dealer,
    string? TurnPlayerId,
    GamePhase Phase,
    string? Info // rövid üzenet: ki következik, ki nyert stb.
);

// Pontszámítás (ÁSZ kezelése: 11 → 1, ha 21 fölé mennénk)
public static class Score
{
    public static int Calculate(IEnumerable<Card> cards)
    {
        int total = 0;
        int aces = 0;

        foreach (var c in cards)
        {
            total += (int)c.Rank;
            if (c.Rank == Rank.Ace) aces++;
        }

        // Ha 21 fölé megyünk, annyi ÁSZ értékét csökkentjük 11→1-re,
        // amennyi szükséges és rendelkezésre áll.
        while (total > 21 && aces > 0)
        {
            total -= 10;
            aces--;
        }

        return total;
    }
}