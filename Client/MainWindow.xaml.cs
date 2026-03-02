using System.Windows;

namespace Client;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel(); // <-- a következő lépésben hozzuk létre
    }
}