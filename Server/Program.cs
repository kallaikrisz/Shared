using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Shared;

// ===== Alap beállítások =====
var port = 50200;
Console.OutputEncoding = Encoding.UTF8;
Console.Title = "Blackjack Server (.NET 10)";

// IPv4 cím(ek) kiírása
var host = Dns.GetHostEntry(Dns.GetHostName());
foreach (var addr in host.AddressList)
    if (addr.AddressFamily == AddressFamily.InterNetwork)
        Console.WriteLine($"Szerver IP: {addr}  Port: {port}");

var listener = new TcpListener(IPAddress.Any, port);
listener.Start();
Console.WriteLine("Szerver elindult. Várakozás kliensekre...");

var hub = new ServerHub();
_ = hub.AcceptLoopAsync(listener);

Console.WriteLine("Kilépéshez Ctrl+C.");
await Task.Delay(Timeout.Infinite);

// ===== Kapcsolatkezelő (Hub) =====
public class ServerHub
{
    private readonly List<ClientConn> _clients = new();
    private readonly GameManager _game = new();
    private readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public async Task AcceptLoopAsync(TcpListener listener)
    {
        while (true)
        {
            var tcp = await listener.AcceptTcpClientAsync();
            var client = new ClientConn(tcp, this);
            lock (_clients) _clients.Add(client);
            _ = client.RunAsync();
        }
    }

    public void Remove(ClientConn c)
    {
        lock (_clients) _clients.Remove(c);
        _game.RemovePlayer(c.PlayerId);
        BroadcastState("Játékos kilépett.");
    }

    public async Task HandleAsync(ClientConn c, string jsonLine)
    {
        using var doc = JsonDocument.Parse(jsonLine);
        var type = doc.RootElement.GetProperty("type").GetString();

        switch (type)
        {
            case MsgTypes.Join:
                {
                    var name = doc.RootElement.TryGetProperty("name", out var je) ? je.GetString() : "Player";
                    var pid = _game.AddPlayer(name ?? "Player");
                    c.PlayerId = pid;

                    // ⬇️ NAPLÓZÁS A KONZOLRA
                    Console.WriteLine($"{DateTime.Now:HH:mm:ss} JOIN  {name} -> {pid}");

                    await c.SendAsync(new WelcomeMessage(pid), _json);
                    BroadcastState($"{name} csatlakozott.");
                    break;
                }
            case MsgTypes.StartGame:
                {
                    if (c.PlayerId is null) break;

                    // ⬇️ NAPLÓ
                    Console.WriteLine($"{DateTime.Now:HH:mm:ss} START by {c.PlayerId}");

                    _game.StartGame();
                    BroadcastState("Új leosztás.");
                    break;
                }
            case MsgTypes.Hit:
                {
                    if (c.PlayerId is null) break;
                    if (_game.Hit(c.PlayerId))
                    {
                        // ⬇️ NAPLÓ
                        Console.WriteLine($"{DateTime.Now:HH:mm:ss} HIT   {c.PlayerId}");

                        BroadcastState($"{c.PlayerId} húzott.");
                    }
                    else
                    {
                        await c.SendAsync(new ErrorMessage("NotYourTurnOrInvalid"), _json);
                    }
                    break;
                }
            case MsgTypes.Stand:
                {
                    if (c.PlayerId is null) break;
                    if (_game.Stand(c.PlayerId))
                    {
                        // ⬇️ NAPLÓ
                        Console.WriteLine($"{DateTime.Now:HH:mm:ss} STAND {c.PlayerId}");

                        BroadcastState($"{c.PlayerId} megállt.");
                    }
                    else
                    {
                        await c.SendAsync(new ErrorMessage("NotYourTurnOrInvalid"), _json);
                    }
                    break;
                }
        }
    }

    public void BroadcastState(string info)
    {
        var state = _game.GetState(info);
        var msg = new GameStateMessage(state);
        var line = JsonSerializer.Serialize(msg, _json) + "\n";
        lock (_clients)
        {
            foreach (var c in _clients.ToArray())
                _ = c.TryWriteLineAsync(line);
        }
    }
}

public class ClientConn
{
    private readonly TcpClient _tcp;
    private readonly ServerHub _hub;
    private readonly StreamReader _reader;
    private readonly StreamWriter _writer;
    public string? PlayerId { get; set; }

    public ClientConn(TcpClient tcp, ServerHub hub)
    {
        _tcp = tcp;
        _hub = hub;
        var ns = tcp.GetStream();
        _reader = new StreamReader(ns, Encoding.UTF8);
        _writer = new StreamWriter(ns, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
    }

    public async Task RunAsync()
    {
        try
        {
            while (true)
            {
                var line = await _reader.ReadLineAsync();
                if (line == null) break;
                await _hub.HandleAsync(this, line);
            }
        }
        catch { /* kliens szakadt */ }
        finally
        {
            _tcp.Close();
            _hub.Remove(this);
        }
    }

    public Task SendAsync<T>(T obj, JsonSerializerOptions json) =>
        _writer.WriteLineAsync(JsonSerializer.Serialize(obj, json));

    public Task TryWriteLineAsync(string line)
    {
        try { return _writer.WriteLineAsync(line); }
        catch { return Task.CompletedTask; }
    }
}

// ===== Játékmotor =====
public class GameManager
{
    private readonly Dictionary<string, Player> _players = new(); // P1..P8
    private readonly Dealer _dealer = new();
    private List<Card> _deck = new();
    private int _turnIndex = -1;
    private GamePhase _phase = GamePhase.Lobby;

    public string AddPlayer(string name)
    {
        for (int i = 1; i <= 8; i++)
        {
            var id = $"P{i}";
            if (!_players.ContainsKey(id))
            {
                _players[id] = new Player(id, name);
                return id;
            }
        }
        return "FULL";
    }

    public void RemovePlayer(string? id)
    {
        if (id != null && _players.Remove(id))
        {
            if (_players.Count == 0) Reset();
        }
    }

    public void StartGame()
    {
        if (_players.Count == 0) return;
        _phase = GamePhase.Dealing;
        _deck = Deck.CreateShuffled();
        foreach (var p in _players.Values)
        {
            p.Cards.Clear();
            p.Status = PlayerStatus.Playing;
        }
        _dealer.Cards.Clear();
        _dealer.Reveal = false;

        // osztás: mindenkinek 2, dealernek 2
        foreach (var _ in Enumerable.Range(0, 2))
        {
            foreach (var p in _players.Values) p.Cards.Add(_deck.Pop());
            _dealer.Cards.Add(_deck.Pop());
        }

        _turnIndex = 0;
        _phase = GamePhase.Playing;
        AdvanceIfNeeded();
    }

    public bool Hit(string playerId)
    {
        if (_phase != GamePhase.Playing) return false;
        if (!IsCurrentPlayer(playerId, out var p)) return false;

        p.Cards.Add(_deck.Pop());
        if (Score.Calculate(p.Cards) > 21) p.Status = PlayerStatus.Bust;

        AdvanceIfNeeded();
        return true;
    }

    public bool Stand(string playerId)
    {
        if (_phase != GamePhase.Playing) return false;
        if (!IsCurrentPlayer(playerId, out var p)) return false;

        p.Status = PlayerStatus.Stand;
        AdvanceIfNeeded();
        return true;
    }

    private void AdvanceIfNeeded()
    {
        while (_phase == GamePhase.Playing)
        {
            var order = _players.Values.OrderBy(x => x.Id).ToList();
            if (_turnIndex >= order.Count)
            {
                _phase = GamePhase.DealerTurn;
                DealerPlay();
                EvaluateResults();
                break;
            }

            var current = order[_turnIndex];
            var sc = Score.Calculate(current.Cards);
            if (current.Status == PlayerStatus.Playing && sc < 21) break;

            _turnIndex++; // lépünk a következő játékosra
        }
    }

    private void DealerPlay()
    {
        while (Score.Calculate(_dealer.Cards) < 17)
            _dealer.Cards.Add(_deck.Pop());
        _dealer.Reveal = true;
    }

    private void EvaluateResults()
    {
        _phase = GamePhase.Finished;
        var dealerScore = Score.Calculate(_dealer.Cards);
        foreach (var p in _players.Values)
        {
            var ps = Score.Calculate(p.Cards);
            bool playerBust = ps > 21;
            bool dealerBust = dealerScore > 21;

            // Oktatási célból a státuszt egységesen "Result"-ra tesszük.
            // (Későbbi lépés: külön Win/Lose/Push tárolása.)
            p.Status = PlayerStatus.Result;
        }
    }

    private bool IsCurrentPlayer(string playerId, out Player p)
    {
        p = null!;
        var order = _players.Values.OrderBy(x => x.Id).ToList();
        if (_turnIndex < 0 || _turnIndex >= order.Count) return false;
        p = order[_turnIndex];
        if (p.Id != playerId) return false;

        return p.Status == PlayerStatus.Playing;
    }

    public GameStateDto GetState(string? info)
    {
        var players = _players.Values
            .OrderBy(p => p.Id)
            .Select(p => new PlayerDto(
                p.Id, p.Name, p.Cards.ToList(),
                Score.Calculate(p.Cards), p.Status))
            .ToList();

        var dealer = new DealerDto(
            _dealer.Reveal ? _dealer.Cards.ToList()
                           : new List<Card> { _dealer.Cards.FirstOrDefault() },
            _dealer.Reveal ? Score.Calculate(_dealer.Cards) : 0,
            _dealer.Reveal);

        string? turnId = null;
        if (_phase == GamePhase.Playing && _players.Count > 0)
        {
            var order = _players.Values.OrderBy(x => x.Id).ToList();
            if (_turnIndex >= 0 && _turnIndex < order.Count)
                turnId = order[_turnIndex].Id;
        }

        return new GameStateDto(players, dealer, turnId, _phase, info);
    }

    private void Reset()
    {
        _deck = new();
        _turnIndex = -1;
        _phase = GamePhase.Lobby;
        _dealer.Cards.Clear();
        _dealer.Reveal = false;
    }

    private class Player
    {
        public string Id { get; }
        public string Name { get; }
        public List<Card> Cards { get; } = new();
        public PlayerStatus Status { get; set; } = PlayerStatus.Waiting;
        public Player(string id, string name) { Id = id; Name = name; }
    }

    private class Dealer
    {
        public List<Card> Cards { get; } = new();
        public bool Reveal { get; set; }
    }
}

// ===== Pakli =====
file static class Deck
{
    public static List<Card> CreateShuffled()
    {
        var deck = new List<Card>();
        foreach (Suit s in Enum.GetValues(typeof(Suit)))
        {
            deck.AddRange(new[]{
                new Card(s, Rank.Two), new Card(s, Rank.Three), new Card(s, Rank.Four), new Card(s, Rank.Five),
                new Card(s, Rank.Six), new Card(s, Rank.Seven), new Card(s, Rank.Eight), new Card(s, Rank.Nine),
                new Card(s, Rank.Ten), new Card(s, Rank.Jack), new Card(s, Rank.Queen), new Card(s, Rank.King), new Card(s, Rank.Ace)
            });
        }
        return deck.OrderBy(_ => Guid.NewGuid()).ToList();
    }

    public static Card Pop(this List<Card> deck)
    {
        var last = deck[^1];
        deck.RemoveAt(deck.Count - 1);
        return last;
    }
}