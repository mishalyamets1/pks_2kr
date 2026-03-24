using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace WpfApp1;

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow : Window
{
    private readonly ObservableCollection<NetworkInterfaceViewModel> _interfaces = [];
    private readonly ObservableCollection<string> _urlHistory = [];
    private readonly string _historyFilePath;

    public MainWindow()
    {
        InitializeComponent();
        _historyFilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WpfApp1",
            "url_history.json");
        InterfacesListBox.ItemsSource = _interfaces;
        UrlHistoryListBox.ItemsSource = _urlHistory;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        LoadInterfaces();
        LoadUrlHistory();
    }

    private void LoadInterfaces()
    {
        _interfaces.Clear();

        foreach (NetworkInterface networkInterface in NetworkInterface.GetAllNetworkInterfaces())
        {
            IPInterfaceProperties ipProperties = networkInterface.GetIPProperties();

            UnicastIPAddressInformation? ipv4Info = ipProperties.UnicastAddresses
                .FirstOrDefault(address => address.Address.AddressFamily == AddressFamily.InterNetwork);

            string ipv4Address = ipv4Info?.Address.ToString() ?? "Не найден";
            string subnetMask = ipv4Info?.IPv4Mask?.ToString() ?? "Не найдена";
            string macAddress = FormatMacAddress(networkInterface.GetPhysicalAddress());
            string status = networkInterface.OperationalStatus.ToString();
            string speed = FormatSpeed(networkInterface.Speed);
            string interfaceType = networkInterface.NetworkInterfaceType.ToString();

            _interfaces.Add(new NetworkInterfaceViewModel
            {
                Name = networkInterface.Name,
                Description = networkInterface.Description,
                IpAddress = ipv4Address,
                SubnetMask = subnetMask,
                MacAddress = macAddress,
                Status = status,
                Speed = speed,
                InterfaceType = interfaceType
            });
        }

        if (_interfaces.Count > 0)
        {
            InterfacesListBox.SelectedIndex = 0;
        }
        else
        {
            InterfaceDetailsTextBox.Text = "Сетевые интерфейсы не найдены.";
        }
    }

    private void InterfacesListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (InterfacesListBox.SelectedItem is not NetworkInterfaceViewModel selected)
        {
            InterfaceDetailsTextBox.Clear();
            return;
        }

        InterfaceDetailsTextBox.Text = $"Название: {selected.Name}\n" +
                                       $"Описание: {selected.Description}\n" +
                                       $"IP-адрес: {selected.IpAddress}\n" +
                                       $"Маска подсети: {selected.SubnetMask}\n" +
                                       $"MAC-адрес: {selected.MacAddress}\n" +
                                       $"Состояние подключения: {selected.Status}\n" +
                                       $"Скорость соединения: {selected.Speed}\n" +
                                       $"Тип интерфейса: {selected.InterfaceType}";
    }

    private void RefreshInterfacesButton_Click(object sender, RoutedEventArgs e)
    {
        LoadInterfaces();
        AppendResult("Список сетевых интерфейсов обновлен.");
    }

    private void AnalyzeUrlButton_Click(object sender, RoutedEventArgs e)
    {
        string input = UrlInputTextBox.Text.Trim();

        if (!TryCreateUri(input, out Uri? uri))
        {
            AppendResult("Некорректный URL/URI. Введите адрес в абсолютном формате, например: https://example.com/path?x=1#part");
            return;
        }

        StringBuilder sb = new();
        sb.AppendLine($"Введенный URL: {uri.AbsoluteUri}");
        sb.AppendLine($"Схема (протокол): {uri.Scheme}");
        sb.AppendLine($"Хост: {uri.Host}");
        sb.AppendLine($"Порт: {(uri.IsDefaultPort ? "по умолчанию" : uri.Port)}");
        sb.AppendLine($"Путь: {uri.AbsolutePath}");
        sb.AppendLine($"Параметры запроса: {(string.IsNullOrWhiteSpace(uri.Query) ? "отсутствуют" : uri.Query)}");
        sb.AppendLine($"Фрагмент: {(string.IsNullOrWhiteSpace(uri.Fragment) ? "отсутствует" : uri.Fragment)}");
        sb.AppendLine($"Адрес loopback: {(IsLoopbackHost(uri.Host) ? "да" : "нет")}");

        AppendResult(sb.ToString().TrimEnd());
        AddToHistory(uri.AbsoluteUri);
    }

    private async void PingButton_Click(object sender, RoutedEventArgs e)
    {
        string input = UrlInputTextBox.Text.Trim();

        if (!TryCreateUri(input, out Uri? uri))
        {
            AppendResult("Ping: некорректный URL/URI.");
            return;
        }

        try
        {
            using Ping ping = new();
            PingReply reply = await ping.SendPingAsync(uri.Host, 3000);

            if (reply.Status == IPStatus.Success)
            {
                AppendResult($"Ping {uri.Host}: OK, время={reply.RoundtripTime} мс, адрес={reply.Address}");
            }
            else
            {
                AppendResult($"Ping {uri.Host}: {reply.Status}");
            }
        }
        catch (Exception ex)
        {
            AppendResult($"Ошибка Ping для {uri.Host}: {ex.Message}");
        }
    }

    private async void DnsButton_Click(object sender, RoutedEventArgs e)
    {
        string input = UrlInputTextBox.Text.Trim();

        if (!TryCreateUri(input, out Uri? uri))
        {
            AppendResult("DNS: некорректный URL/URI.");
            return;
        }

        try
        {
            IPAddress[] addresses = await Dns.GetHostAddressesAsync(uri.Host);

            if (addresses.Length == 0)
            {
                AppendResult($"DNS для {uri.Host}: IP-адреса не найдены.");
                return;
            }

            StringBuilder sb = new();
            sb.AppendLine($"DNS для {uri.Host}:");

            foreach (IPAddress ipAddress in addresses)
            {
                sb.AppendLine($"- {ipAddress} ({DetermineAddressType(ipAddress)})");
            }

            AppendResult(sb.ToString().TrimEnd());
        }
        catch (Exception ex)
        {
            AppendResult($"Ошибка DNS для {uri.Host}: {ex.Message}");
        }
    }

    private void UrlHistoryListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (UrlHistoryListBox.SelectedItem is not string selectedUrl)
        {
            return;
        }

        UrlInputTextBox.Text = selectedUrl;
        AnalyzeUrlButton_Click(sender, new RoutedEventArgs());
    }

    private void AddToHistory(string url)
    {
        int existingIndex = _urlHistory.IndexOf(url);

        if (existingIndex >= 0)
        {
            _urlHistory.RemoveAt(existingIndex);
        }

        _urlHistory.Insert(0, url);

        while (_urlHistory.Count > 50)
        {
            _urlHistory.RemoveAt(_urlHistory.Count - 1);
        }

        SaveUrlHistory();
    }

    private void LoadUrlHistory()
    {
        try
        {
            if (!File.Exists(_historyFilePath))
            {
                return;
            }

            string json = File.ReadAllText(_historyFilePath);
            List<string>? loadedUrls = JsonSerializer.Deserialize<List<string>>(json);

            if (loadedUrls is null)
            {
                return;
            }

            foreach (string url in loadedUrls.Where(static x => !string.IsNullOrWhiteSpace(x)))
            {
                _urlHistory.Add(url);
            }
        }
        catch (Exception ex)
        {
            AppendResult($"Не удалось загрузить историю URL: {ex.Message}");
        }
    }

    private void SaveUrlHistory()
    {
        try
        {
            string directoryPath = Path.GetDirectoryName(_historyFilePath) ?? string.Empty;

            if (!Directory.Exists(directoryPath))
            {
                Directory.CreateDirectory(directoryPath);
            }

            string json = JsonSerializer.Serialize(_urlHistory, new JsonSerializerOptions
            {
                WriteIndented = true
            });

            File.WriteAllText(_historyFilePath, json);
        }
        catch (Exception ex)
        {
            AppendResult($"Не удалось сохранить историю URL: {ex.Message}");
        }
    }

    private static bool TryCreateUri(string input, [NotNullWhen(true)] out Uri? uri)
    {
        uri = null!;

        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        if (!input.Contains("://", StringComparison.Ordinal))
        {
            input = "https://" + input;
        }

        return Uri.TryCreate(input, UriKind.Absolute, out uri);
    }

    private void AppendResult(string message)
    {
        string timestampedMessage = $"[{DateTime.Now:HH:mm:ss}] {message}";

        if (string.IsNullOrWhiteSpace(ResultsTextBox.Text))
        {
            ResultsTextBox.Text = timestampedMessage;
            return;
        }

        ResultsTextBox.AppendText(Environment.NewLine + Environment.NewLine + timestampedMessage);
        ResultsTextBox.ScrollToEnd();
    }

    private static string FormatMacAddress(PhysicalAddress address)
    {
        byte[] bytes = address.GetAddressBytes();
        return bytes.Length == 0
            ? "Не найден"
            : string.Join("-", bytes.Select(static b => b.ToString("X2")));
    }

    private static string FormatSpeed(long bitsPerSecond)
    {
        if (bitsPerSecond <= 0)
        {
            return "Неизвестно";
        }

        double mbps = bitsPerSecond / 1_000_000d;
        return $"{mbps:F2} Мбит/с";
    }

    private static string DetermineAddressType(IPAddress address)
    {
        if (IPAddress.IsLoopback(address))
        {
            return "loopback";
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (address.IsIPv6LinkLocal || address.IsIPv6SiteLocal)
            {
                return "локальный";
            }

            return "публичный";
        }

        byte[] bytes = address.GetAddressBytes();

        bool isPrivateV4 = bytes[0] == 10 ||
                           (bytes[0] == 172 && bytes[1] is >= 16 and <= 31) ||
                           (bytes[0] == 192 && bytes[1] == 168) ||
                           (bytes[0] == 169 && bytes[1] == 254);

        return isPrivateV4 ? "локальный" : "публичный";
    }

    private static bool IsLoopbackHost(string host)
    {
        if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return IPAddress.TryParse(host, out IPAddress? ip) && IPAddress.IsLoopback(ip);
    }

    private sealed class NetworkInterfaceViewModel
    {
        public required string Name { get; init; }
        public required string Description { get; init; }
        public required string IpAddress { get; init; }
        public required string SubnetMask { get; init; }
        public required string MacAddress { get; init; }
        public required string Status { get; init; }
        public required string Speed { get; init; }
        public required string InterfaceType { get; init; }

        public string Summary => $"{Status} | {IpAddress} | {InterfaceType}";
    }
}