using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows.Input;
using Shared;

namespace Client;

public class MainViewModel : INotifyPropertyChanged
{
    private readonly NetworkClient _net = new(); // <- köv. lépésben hozzuk létre
    private readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);
    private string? _playerId;

    public event PropertyChangedEventHandler? PropertyChanged;
    void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    // ---- Bindolható tulajdonságok ----
    private string _serverIp = "127.0.0.1";
    public string ServerIp { get => _serverIp; set { _serverIp = value; OnPropertyChanged(); } }

    private string _serverPort = "50200";
    public string ServerPort { get => _serverPort; set { _serverPort = value; OnPropertyChanged(); } }

    private string _playerName = "Tanulo";
    public string PlayerName { get => _playerName; set { _playerName = value; OnPropertyChanged(); } }

    private bool _canStart;
    public bool CanStart { get => _canStart; set { _canStart = value; OnPropertyChanged(); } }

    private bool _canHit;
    public bool CanHit { get => _canHit; set { _canHit = value; OnPropertyChanged(); } }

    private bool _canStand;
    public bool CanStand { get => _canStand; set { _canStand = value; OnPropertyChanged(); } }

    private string _info = "";
    public string Info { get => _info; set { _info = value; OnPropertyChanged(); } }

    public ObservableCollection<string> DealerCards { get; } = new();
    private string _dealerScoreText = "Pont: 0";
    public string DealerScoreText { get => _dealerScoreText; set { _dealerScoreText = value; OnPropertyChanged(); } }

    // ---- Parancsok ----
    public ICommand ConnectCommand => new Relay(async _ =>
    {
        if (!int.TryParse(ServerPort, out var port)) { Info = "Érvénytelen port."; return; }

        await _net.ConnectAsync(ServerIp, port);
        _net.OnLine += HandleLine;

        await _net.SendAsync(new JoinMessage(PlayerName), _json);
        Info = "Kapcsolódva. Csatlakozás elküldve.";
    });

    public ICommand StartCommand => new Relay(async _ =>
    {
        if (_playerId is null) return;
        await _net.SendAsync(new StartGameMessage(_playerId), _json);
    });

    public ICommand HitCommand => new Relay(async _ =>
    {
        if (_playerId is null) return;
        await _net.SendAsync(new HitMessage(_playerId), _json);
    });

    public ICommand StandCommand => new Relay(async _ =>
    {
        if (_playerId is null) return;
        await _net.SendAsync(new StandMessage(_playerId), _json);
    });

    // ---- Bejövő üzenetek feldolgozása ----
    private void HandleLine(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var type = doc.RootElement.GetProperty("type").GetString();

            switch (type)
            {
                case MsgTypes.Welcome:
                    _playerId = doc.RootElement.GetProperty("playerId").GetString();
                    Info = $"Azonosítód: {_playerId}. Várakozás a játékosokra.";
                    CanStart = true; // oktatási egyszerűsítés: bárki indíthat
                    break;

                case MsgTypes.GameState:
                    {
                        var msg = JsonSerializer.Deserialize<GameStateMessage>(line, _json)!;
                        ApplyState(msg.state);
                        break;
                    }
                case MsgTypes.Error:
                    {
                        var reason = doc.RootElement.GetProperty("reason").GetString();
                        Info = $"Hiba: {reason}";
                        break;
                    }
            }
        }
        catch
        {
            // JSON parse hiba – egyszerűsítés: most nem logoljuk külön
        }
    }

    private void ApplyState(GameStateDto s)
    {
        Info = s.Info ?? "";

        // Dealer megjelenítés
        DealerCards.Clear();

        if (s.Dealer?.Cards != null && s.Dealer.Cards.Count > 0)
        {
            foreach (var c in s.Dealer.Cards)
                DealerCards.Add(c is null ? "[?]" : c.ToString());
        }
        else
        {
            DealerCards.Add("[?]");
        }

        DealerScoreText = (s.Dealer?.Reveal == true) ? $"Pont: {s.Dealer.Score}" : "Pont: ?";
    }

    // ---- Egyszerű RelayCommand ----
    public class Relay : ICommand
    {
        private readonly Func<object?, Task> _exec;
        public Relay(Func<object?, Task> exec) { _exec = exec; }
        public bool CanExecute(object? parameter) => true;
        public async void Execute(object? parameter) => await _exec(parameter);
        public event EventHandler? CanExecuteChanged;
    }
}