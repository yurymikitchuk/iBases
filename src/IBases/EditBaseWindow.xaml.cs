using System.Windows;
using System.Windows.Controls;
using IBases.Models;
using IBases.Services;
using IBases.V8i;
using Microsoft.Win32;

namespace IBases;

public partial class EditBaseWindow : Window
{
    private const string DisableLocalSpeechSwitch = "/DisableLocalSpeech";

    private readonly string _id;
    private readonly UiPrefs _prefs;
    private string? _iconKey;
    private int _step; // 0 = location, 1 = launch
    private double _fittedHeight;

    public EditBaseWindow(BaseNode node, UiPrefs prefs)
    {
        if (node.IsGroup || node.IsExternal)
            throw new ArgumentException("Редактируются только локальные информационные базы.");

        _id = node.Id;
        _prefs = prefs;
        InitializeComponent();
        DialogWindow.SuppressStartupFlash(this);
        FillCombos();
        FillFolderChoices(node.Folder);
        LoadFromNode(node);
        UpdateConnectPanels();
        ShowStep(0);
        Loaded += (_, _) =>
        {
            LockFittedHeight();
            DialogWindow.CenterOnOwner(this);
        };
    }

    private void OnIconPickClick(object sender, RoutedEventArgs e)
    {
        if (!IconPickerWindow.TryPick(this, _iconKey, out var key))
            return;
        _iconKey = key;
        RefreshIconPreview();
    }

    private void RefreshIconPreview()
    {
        IconPreview.Source = new System.Windows.Media.Imaging.BitmapImage(
            new Uri(IbIconCatalog.ResolvePackUri(_iconKey), UriKind.Absolute));
    }

    private void FillCombos()
    {
        AddCombo(ArchBox, AppArch.Unspecified, AppArchText.ToDisplay(AppArch.Unspecified));
        AddCombo(ArchBox, AppArch.X86, AppArchText.ToDisplay(AppArch.X86));
        AddCombo(ArchBox, AppArch.X86Preferred, AppArchText.ToDisplay(AppArch.X86Preferred));
        AddCombo(ArchBox, AppArch.X86_64, AppArchText.ToDisplay(AppArch.X86_64));
        AddCombo(ArchBox, AppArch.X86_64Preferred, AppArchText.ToDisplay(AppArch.X86_64Preferred));

        AddCombo(SpeedBox, ClientConnectionSpeed.Normal, ClientConnectionSpeedText.ToDisplay(ClientConnectionSpeed.Normal));
        AddCombo(SpeedBox, ClientConnectionSpeed.Low, ClientConnectionSpeedText.ToDisplay(ClientConnectionSpeed.Low));
        AddCombo(SpeedBox, ClientConnectionSpeed.Unspecified, ClientConnectionSpeedText.ToDisplay(ClientConnectionSpeed.Unspecified));

        AddCombo(WsaBox, "", "Не задано");
        AddCombo(WsaBox, "1", "Включено");
        AddCombo(WsaBox, "0", "Выключено");
    }

    private void FillFolderChoices(string currentFolder)
    {
        FolderBox.Items.Clear();
        var current = NormalizeFolderPath(currentFolder);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var choice in IbasesStore.ListFolderChoices())
        {
            if (!seen.Add(choice.Path)) continue;
            AddCombo(FolderBox, choice.Path, choice.Display);
        }

        if (seen.Add(current))
            AddCombo(FolderBox, current, current == "/" ? "Корень списка" : current);

        SelectTag(FolderBox, current);
    }

    private static string NormalizeFolderPath(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return "/";
        var p = folder.Replace('\\', '/').Trim();
        if (!p.StartsWith('/')) p = "/" + p;
        if (p.Length > 1) p = p.TrimEnd('/');
        return p;
    }

    private static void AddCombo(ComboBox box, object tag, string text)
        => box.Items.Add(new ComboBoxItem { Content = text, Tag = tag });

    private void LoadFromNode(BaseNode node)
    {
        NameBox.Text = node.Title;
        VersionBox.Text = node.Version;
        CommentBox.Text = node.Comment;
        _iconKey = node.IconKey;
        RefreshIconPreview();

        // Stock: DisableLocalSpeechToText=; legacy iBases: /DisableLocalSpeech in AdditionalParameters.
        var additional = node.AdditionalParameters ?? "";
        DisableSpeechCheck.IsChecked = node.DisableLocalSpeechToText
                                       || LaunchBuilder.ContainsSwitch(additional, DisableLocalSpeechSwitch);
        AdditionalBox.Text = LaunchBuilder.RemoveSwitch(additional, DisableLocalSpeechSwitch);

        if (ConnectInfo.TryParse(node.ConnectString, out var connect))
        {
            switch (connect.Kind)
            {
                case ConnectInfo.ConnectKind.Web:
                    KindWebRadio.IsChecked = true;
                    WebUrlBox.Text = connect.WebUrl;
                    break;
                case ConnectInfo.ConnectKind.Server:
                    KindServerRadio.IsChecked = true;
                    ServerBox.Text = connect.Server;
                    RefBox.Text = connect.Ref;
                    break;
                default:
                    KindFileRadio.IsChecked = true;
                    FilePathBox.Text = connect.FilePath;
                    break;
            }
        }
        else
        {
            KindFileRadio.IsChecked = true;
            FilePathBox.Text = "";
        }

        switch (node.AppMode)
        {
            case ClientAppMode.ThinClient:
                AppThinRadio.IsChecked = true;
                break;
            case ClientAppMode.WebClient:
                AppWebRadio.IsChecked = true;
                break;
            case ClientAppMode.ThickClient:
                AppThickRadio.IsChecked = true;
                break;
            default:
                AppAutoRadio.IsChecked = true;
                break;
        }

        if (node.UseWindowsAuth == false)
            WaPromptRadio.IsChecked = true;
        else
            WaAutoRadio.IsChecked = true;

        SelectTag(ArchBox, AppArchText.Parse(node.AppArchField));
        SelectTag(SpeedBox, node.ConnectionSpeed);
        SelectTag(WsaBox, FormatTri(node.UseWebServerOsAuth));
    }

    private static string FormatTri(bool? value) => value switch
    {
        true => "1",
        false => "0",
        _ => ""
    };

    private static void SelectTag(ComboBox box, object? tag)
    {
        foreach (ComboBoxItem item in box.Items)
        {
            if (Equals(item.Tag, tag) || (item.Tag?.ToString() == tag?.ToString()))
            {
                box.SelectedItem = item;
                return;
            }
        }

        if (box.Items.Count > 0)
            box.SelectedIndex = 0;
    }

    private static T GetTag<T>(ComboBox box)
    {
        if (box.SelectedItem is ComboBoxItem { Tag: T value })
            return value;
        return default!;
    }

    private void OnConnectKindChanged(object sender, RoutedEventArgs e)
        => UpdateConnectPanels();

    private void UpdateConnectPanels()
    {
        var isFile = KindFileRadio.IsChecked == true;
        var isWeb = KindWebRadio.IsChecked == true;
        var isServer = KindServerRadio.IsChecked == true;

        // Keep all location fields visible to avoid layout jump; toggle availability only.
        FilePanel.IsEnabled = isFile;
        WebPanel.IsEnabled = isWeb;
        ServerPanel.IsEnabled = isServer;

        AppWebRadio.IsEnabled = isWeb;
        if (!isWeb && AppWebRadio.IsChecked == true)
            AppAutoRadio.IsChecked = true;
    }

    private void ShowStep(int step)
    {
        _step = step;
        var onLaunch = step == 1;

        Page1.Visibility = onLaunch ? Visibility.Collapsed : Visibility.Visible;
        Page2.Visibility = onLaunch ? Visibility.Visible : Visibility.Collapsed;

        BackButton.IsEnabled = onLaunch;
        NextButton.Visibility = onLaunch ? Visibility.Collapsed : Visibility.Visible;
        DoneButton.Visibility = onLaunch ? Visibility.Visible : Visibility.Collapsed;

        NextButton.IsDefault = !onLaunch;
        DoneButton.IsDefault = onLaunch;

        if (_fittedHeight > 0)
        {
            SizeToContent = SizeToContent.Manual;
            Height = _fittedHeight;
        }
    }

    private void LockFittedHeight()
    {
        // Measure both wizard pages and keep the taller one so step switch never clips.
        UpdateLayout();
        var page1Height = ActualHeight;

        Page1.Visibility = Visibility.Collapsed;
        Page2.Visibility = Visibility.Visible;
        SizeToContent = SizeToContent.Height;
        UpdateLayout();
        var page2Height = ActualHeight;

        Page2.Visibility = Visibility.Collapsed;
        Page1.Visibility = Visibility.Visible;
        UpdateLayout();

        _fittedHeight = Math.Max(Math.Max(page1Height, page2Height), MinHeight);
        SizeToContent = SizeToContent.Manual;
        MinHeight = _fittedHeight;
        Height = _fittedHeight;
    }

    private void OnBackClick(object sender, RoutedEventArgs e)
        => ShowStep(0);

    private void OnNextClick(object sender, RoutedEventArgs e)
    {
        if (!ValidateStep1(askDuplicateConnect: true))
            return;
        UpdateConnectPanels();
        ShowStep(1);
    }

    private void OnOpenFilePathClick(object sender, RoutedEventArgs e)
        => ShellReveal.OpenPath(this, FilePathBox.Text);

    private void OnBrowseFileClick(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = "Каталог информационной базы",
            Multiselect = false
        };
        if (!string.IsNullOrWhiteSpace(FilePathBox.Text) && System.IO.Directory.Exists(FilePathBox.Text))
            dlg.FolderName = FilePathBox.Text;

        if (dlg.ShowDialog(this) == true)
            FilePathBox.Text = dlg.FolderName;
    }

    private bool ValidateStep1(bool askDuplicateConnect)
    {
        if (string.IsNullOrWhiteSpace(NameBox.Text))
        {
            AppMessageWindow.Show(this, "Укажите наименование информационной базы.", Title);
            NameBox.Focus();
            return false;
        }

        var name = NameBox.Text.Trim();
        if (IbasesStore.IsNameTaken(name, _id))
        {
            AppMessageWindow.Show(this, IbasesStore.DuplicateNameMessage, Title);
            NameBox.Focus();
            return false;
        }

        if (!TryBuildConnect(out var connect, out var error))
        {
            AppMessageWindow.Show(this, error, Title);
            return false;
        }

        if (askDuplicateConnect)
        {
            var existingByConnect = IbasesStore.FindNameByConnect(connect, _id);
            if (existingByConnect != null
                && !AppConfirmWindow.Confirm(
                    this,
                    IbasesStore.FormatDuplicateConnectMessage(existingByConnect),
                    Title))
                return false;
        }

        return true;
    }

    private void OnDoneClick(object sender, RoutedEventArgs e)
    {
        // Duplicate Connect was already confirmed on «Далее».
        if (!ValidateStep1(askDuplicateConnect: false))
        {
            ShowStep(0);
            return;
        }

        if (!TryBuildConnect(out var connectValue, out _))
        {
            ShowStep(0);
            return;
        }

        var folder = NormalizeFolderPath(GetTag<string>(FolderBox));

        var name = NameBox.Text.Trim();
        var app = ReadAppMode();
        var arch = GetTag<AppArch>(ArchBox);
        var speed = GetTag<ClientConnectionSpeed>(SpeedBox);
        var wa = WaPromptRadio.IsChecked == true ? "0" : "1";
        var wsa = KindWebRadio.IsChecked == true ? GetTag<string>(WsaBox) : "";
        var version = VersionBox.Text.Trim();
        // Keep AdditionalParameters free of /DisableLocalSpeech — stock key is DisableLocalSpeechToText=.
        var additional = LaunchBuilder.RemoveSwitch(AdditionalBox.Text.Trim(), DisableLocalSpeechSwitch);
        var disableSpeech = DisableSpeechCheck.IsChecked == true;
        var comment = CommentBox.Text.Trim();

        try
        {
            var ok = IbasesStore.TryUpdate(_id, section =>
            {
                section.Name = name;
                section.Set("Connect", connectValue);
                section.Set("Folder", folder);
                section.Set("App", V8iSection.FormatApp(app));
                section.SetOrRemove("Version", version);
                section.SetOrRemove("AppArch", AppArchText.ToV8i(arch));
                section.SetOrRemove("ClientConnectionSpeed", V8iSection.FormatConnectionSpeed(speed));
                section.Set("WA", wa);
                section.SetOrRemove("WSA", string.IsNullOrEmpty(wsa) ? null : wsa);
                section.Set("DisableLocalSpeechToText", V8iSection.FormatDisableLocalSpeechToText(disableSpeech));
                section.SetOrRemove("AdditionalParameters", additional);
            });

            if (!ok)
            {
                AppMessageWindow.Show(this,
                    "Не удалось сохранить: база не найдена или помечена как внешняя (External=1).",
                    Title);
                return;
            }

            var comments = _prefs.Comments ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(comment))
                comments.Remove(_id);
            else
                comments[_id] = comment;
            _prefs.SetBaseIconKey(_id, _iconKey);
            _prefs.Save();

            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            AppMessageWindow.Show(this,
                "Ошибка записи ibases.v8i:\n" + ex.Message,
                Title);
        }
    }

    private bool TryBuildConnect(out string connect, out string error)
    {
        connect = "";
        error = "";

        if (KindFileRadio.IsChecked == true)
        {
            var path = FilePathBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(path))
            {
                error = "Укажите каталог информационной базы.";
                FilePathBox.Focus();
                return false;
            }

            connect = ConnectInfo.FormatFile(path);
            return true;
        }

        if (KindWebRadio.IsChecked == true)
        {
            var url = WebUrlBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(url))
            {
                error = "Укажите адрес информационной базы.";
                WebUrlBox.Focus();
                return false;
            }

            connect = ConnectInfo.FormatWeb(url);
            return true;
        }

        var server = ServerBox.Text.Trim();
        var reference = RefBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(server) || string.IsNullOrWhiteSpace(reference))
        {
            error = "Укажите кластер серверов и имя информационной базы.";
            if (string.IsNullOrWhiteSpace(server)) ServerBox.Focus();
            else RefBox.Focus();
            return false;
        }

        connect = ConnectInfo.FormatServer(server, reference);
        return true;
    }

    private ClientAppMode ReadAppMode()
    {
        if (AppThinRadio.IsChecked == true) return ClientAppMode.ThinClient;
        if (AppWebRadio.IsChecked == true) return ClientAppMode.WebClient;
        if (AppThickRadio.IsChecked == true) return ClientAppMode.ThickClient;
        return ClientAppMode.Auto;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
