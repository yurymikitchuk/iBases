using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using IBases.Models;
using IBases.Services;
using IBases.V8i;
using Microsoft.Win32;

namespace IBases;

public partial class AddWizardWindow : Window
{
    private enum Scenario
    {
        Existing,
        NewEmpty,
        NewFromTemplate,
        Group,
        FromLink
    }

    private readonly UiPrefs _prefs;
    private readonly string _defaultFolder;
    private readonly bool _linkEntryOnly;
    private Scenario _scenario = Scenario.NewEmpty;
    private int _step; // 0 choice, 1 form, 2 launch (bases only)
    private double _fittedHeight;
    private TemplateInfo? _selectedTemplate;
    private bool _templatesLoaded;
    private bool _linkPickStep;
    private V8iSection? _linkSource;
    private string? _iconKey;

    public string? CreatedId { get; private set; }

    public AddWizardWindow(UiPrefs prefs, string? defaultFolder = null)
        : this(prefs, defaultFolder, linkEntryOnly: false)
    {
    }

    private AddWizardWindow(UiPrefs prefs, string? defaultFolder, bool linkEntryOnly)
    {
        _prefs = prefs;
        _defaultFolder = NormalizeFolder(defaultFolder);
        _linkEntryOnly = linkEntryOnly;
        InitializeComponent();
        DialogWindow.SuppressStartupFlash(this);
        FillFolderChoices(GroupParentBox, _defaultFolder);
        FillFolderChoices(BaseFolderBox, _defaultFolder);
        KindFileRadio.IsChecked = true;
        UpdateConnectPanels();
        ApplyListModeRestrictions();
        RefreshIconPreview();
        if (_linkEntryOnly)
            Title = "Добавление информационной базы из файла ссылки";
        ShowStep(0);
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

    /// <summary>
    /// Context-menu entry: pick a .v8i (owned by the already-visible main window), then show
    /// the location/launch steps (no first-page choice).
    /// Returns false if cancelled; true if a base was added (CreatedId set).
    /// </summary>
    public static bool TryImportFromLink(
        Window owner,
        UiPrefs prefs,
        string? defaultFolder,
        out string? createdId)
    {
        createdId = null;

        // Must use the visible owner: OpenFileDialog/AppMessage on an unshown Window crash.
        var fileDlg = new OpenFileDialog
        {
            Title = "Файл ссылки на информационную базу",
            Filter = "Список информационных баз (*.v8i)|*.v8i|Все файлы (*.*)|*.*",
            CheckFileExists = true
        };
        if (fileDlg.ShowDialog(owner) != true)
            return false;

        var sections = IbasesStore.ReadInfoBaseSections(fileDlg.FileName);
        if (sections.Count == 0)
        {
            AppMessageWindow.Show(owner,
                "В выбранном файле нет информационных баз (секций с Connect).",
                "Добавление информационной базы из файла ссылки");
            return false;
        }

        var dlg = new AddWizardWindow(prefs, defaultFolder, linkEntryOnly: true) { Owner = owner };
        dlg.PrepareFromLinkSections(sections);
        dlg.ShowStep(1);
        if (dlg.ShowDialog() != true || string.IsNullOrEmpty(dlg.CreatedId))
            return false;

        createdId = dlg.CreatedId;
        return true;
    }

    /// <summary>In flat list mode creating a new group is disabled (option stays visible).</summary>
    private void ApplyListModeRestrictions()
    {
        if (_prefs.DisplayAsTree)
            return;

        ChoiceGroupRadio.IsEnabled = false;
        if (ChoiceGroupRadio.IsChecked == true)
        {
            ChoiceGroupRadio.IsChecked = false;
            ChoiceNewRadio.IsChecked = true;
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        LockFittedHeight();
        DialogWindow.CenterOnOwner(this);
        if (PageChoice.Visibility == Visibility.Visible)
            ChoiceNewRadio.Focus();
    }

    /// <summary>Keep window size stable across Далее/Назад (measure tallest page once).</summary>
    private void LockFittedHeight()
    {
        if (_fittedHeight > 0)
            return;

        EnsureTemplateTreeLoaded();

        var pages = new FrameworkElement[]
        {
            PageChoice, PageNewKind, PageLinkPick, PageGroup, PageBase, PageLaunch
        };
        double maxHeight = 0;

        foreach (var page in pages)
        {
            foreach (var p in pages)
                p.Visibility = Visibility.Collapsed;
            page.Visibility = Visibility.Visible;

            SizeToContent = SizeToContent.Height;
            UpdateLayout();
            maxHeight = Math.Max(maxHeight, ActualHeight);
        }

        _fittedHeight = Math.Max(maxHeight, MinHeight);
        SizeToContent = SizeToContent.Manual;
        MinHeight = _fittedHeight;
        Height = _fittedHeight;
        UpdateTemplatePickerVisibility();
        ShowStep(_step);
    }

    private void ShowStep(int step)
    {
        _step = step;

        // Step map:
        // 0 = choice
        // 1 = newKind (New*) | group | base (Existing) | link pick or base (FromLink)
        // 2 = base (NewEmpty/NewFromTemplate) | launch (Existing) | base/launch (FromLink)
        // 3 = launch (NewEmpty/NewFromTemplate) | launch (FromLink + pick)
        PageChoice.Visibility = step == 0 ? Visibility.Visible : Visibility.Collapsed;
        PageNewKind.Visibility = step == 1
                                 && _scenario is Scenario.NewEmpty or Scenario.NewFromTemplate
            ? Visibility.Visible
            : Visibility.Collapsed;
        PageLinkPick.Visibility = step == 1 && _scenario == Scenario.FromLink && _linkPickStep
            ? Visibility.Visible
            : Visibility.Collapsed;
        PageGroup.Visibility = step == 1 && _scenario == Scenario.Group
            ? Visibility.Visible
            : Visibility.Collapsed;
        PageBase.Visibility =
            (_scenario == Scenario.Existing && step == 1)
            || (_scenario == Scenario.NewEmpty && step == 2)
            || (_scenario == Scenario.NewFromTemplate && step == 2)
            || (_scenario == Scenario.FromLink && step == BaseStep())
                ? Visibility.Visible
                : Visibility.Collapsed;
        PageLaunch.Visibility =
            (_scenario == Scenario.Existing && step == 2)
            || (_scenario == Scenario.NewEmpty && step == 3)
            || (_scenario == Scenario.NewFromTemplate && step == 3)
            || (_scenario == Scenario.FromLink && step == BaseStep() + 1)
                ? Visibility.Visible
                : Visibility.Collapsed;

        BackButton.IsEnabled = step > 0;
        var onLast = (_scenario == Scenario.Group && step == 1)
                     || (_scenario == Scenario.Existing && step == 2)
                     || (_scenario == Scenario.NewEmpty && step == 3)
                     || (_scenario == Scenario.NewFromTemplate && step == 3)
                     || (_scenario == Scenario.FromLink && step == BaseStep() + 1);
        NextButton.Visibility = onLast ? Visibility.Collapsed : Visibility.Visible;
        DoneButton.Visibility = onLast ? Visibility.Visible : Visibility.Collapsed;
        NextButton.IsDefault = !onLast;
        DoneButton.IsDefault = onLast;

        if (PageNewKind.Visibility == Visibility.Visible)
            UpdateTemplatePickerVisibility();

        if (_fittedHeight > 0)
        {
            SizeToContent = SizeToContent.Manual;
            Height = _fittedHeight;
        }
    }

    private void OnBackClick(object sender, RoutedEventArgs e)
    {
        if (_step <= 0) return;
        if (_linkEntryOnly && _step == 1)
        {
            DialogResult = false;
            Close();
            return;
        }

        ShowStep(_step - 1);
    }

    private void OnNextClick(object sender, RoutedEventArgs e)
    {
        if (_step == 0)
        {
            if (ChoiceGroupRadio.IsChecked == true && _prefs.DisplayAsTree)
            {
                _scenario = Scenario.Group;
                ShowStep(1);
                return;
            }

            if (ChoiceNewRadio.IsChecked == true)
            {
                _scenario = Scenario.NewEmpty;
                ChoiceNewEmptyRadio.IsChecked = true;
                ShowStep(1); // PageNewKind
                return;
            }

            _scenario = Scenario.Existing;
            ApplyScenarioUi();
            ShowStep(1); // PageBase
            return;
        }

        if (_step == 1 && _scenario is Scenario.NewEmpty or Scenario.NewFromTemplate)
        {
            if (ChoiceTemplateRadio.IsChecked == true)
            {
                _scenario = Scenario.NewFromTemplate;
                EnsureTemplateTreeLoaded();
                if (_selectedTemplate == null)
                {
                    AppMessageWindow.Show(this, "Выберите шаблон конфигурации или демобазы.", Title);
                    return;
                }

                ApplyScenarioUi();
                ApplyTemplateDefaults(_selectedTemplate);
                ShowStep(2); // PageBase
                return;
            }

            _scenario = Scenario.NewEmpty;
            _selectedTemplate = null;
            ApplyScenarioUi();
            ShowStep(2); // PageBase
            return;
        }

        if (_scenario == Scenario.FromLink && _step == 1 && _linkPickStep)
        {
            if (!TryApplySelectedLinkBase())
                return;
            ShowStep(2); // PageBase
            return;
        }

        if ((_scenario == Scenario.Existing && _step == 1)
            || (_scenario == Scenario.NewEmpty && _step == 2)
            || (_scenario == Scenario.NewFromTemplate && _step == 2)
            || (_scenario == Scenario.FromLink && _step == BaseStep()))
        {
            // Stock: name / Connect checks before leaving the location step.
            if (!ValidateBasePage(askDuplicateConnect: true))
                return;
            ShowStep(_step + 1);
        }
    }

    private void PrepareFromLinkSections(IReadOnlyList<V8iSection> sections)
    {
        _scenario = Scenario.FromLink;
        _linkSource = null;
        LinkBaseList.Items.Clear();

        if (sections.Count == 1)
        {
            _linkPickStep = false;
            ApplyLinkSection(sections[0]);
            return;
        }

        _linkPickStep = true;
        foreach (var section in sections)
        {
            LinkBaseList.Items.Add(new ListBoxItem
            {
                Content = section.DisplayName,
                Tag = section
            });
        }

        LinkBaseList.SelectedIndex = 0;
        ApplyScenarioUi();
    }

    private bool TryApplySelectedLinkBase()
    {
        if (LinkBaseList.SelectedItem is not ListBoxItem { Tag: V8iSection section })
        {
            AppMessageWindow.Show(this, "Выберите информационную базу из файла.", Title);
            return false;
        }

        ApplyLinkSection(section);
        return true;
    }

    private void OnLinkBaseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_scenario != Scenario.FromLink || !_linkPickStep || _step != 1)
            return;
        if (!TryApplySelectedLinkBase())
            return;
        ShowStep(2);
    }

    private void ApplyLinkSection(V8iSection section)
    {
        _linkSource = section;
        ApplyScenarioUi();

        BaseNameBox.Text = section.DisplayName;
        VersionBox.Text = string.IsNullOrWhiteSpace(section.Version) ? "8.3" : section.Version;

        if (section.UseWindowsAuth == false)
            WaPromptRadio.IsChecked = true;
        else
            WaAutoRadio.IsChecked = true;

        switch (section.AppMode)
        {
            case ClientAppMode.ThinClient:
                AppThinRadio.IsChecked = true;
                break;
            case ClientAppMode.ThickClient:
                AppThickRadio.IsChecked = true;
                break;
            case ClientAppMode.WebClient:
                AppWebRadio.IsChecked = true;
                break;
            default:
                AppAutoRadio.IsChecked = true;
                break;
        }

        if (ConnectInfo.TryParse(section.Connect, out var connect))
        {
            switch (connect.Kind)
            {
                case ConnectInfo.ConnectKind.Web:
                    KindWebRadio.IsChecked = true;
                    WebUrlBox.Text = connect.WebUrl;
                    FilePathBox.Text = "";
                    ServerBox.Text = "";
                    RefBox.Text = "";
                    break;
                case ConnectInfo.ConnectKind.Server:
                    KindServerRadio.IsChecked = true;
                    ServerBox.Text = connect.Server;
                    RefBox.Text = connect.Ref;
                    FilePathBox.Text = "";
                    WebUrlBox.Text = "";
                    break;
                default:
                    KindFileRadio.IsChecked = true;
                    FilePathBox.Text = connect.FilePath;
                    WebUrlBox.Text = "";
                    ServerBox.Text = "";
                    RefBox.Text = "";
                    break;
            }
        }
        else
        {
            KindFileRadio.IsChecked = true;
            FilePathBox.Text = "";
            WebUrlBox.Text = "";
            ServerBox.Text = "";
            RefBox.Text = "";
        }

        UpdateConnectPanels();
    }

    private void ApplyScenarioUi()
    {
        var creating = _scenario is Scenario.NewEmpty or Scenario.NewFromTemplate;
        if (_scenario != Scenario.FromLink)
            KindFileRadio.IsChecked = true;
        KindWebRadio.IsEnabled = !creating;
        KindServerRadio.IsEnabled = !creating;
        FilePathLabel.Text = creating
            ? "Каталог новой информационной базы"
            : "Каталог информационной базы";
        UpdateConnectPanels();
    }

    private void EnsureTemplateTreeLoaded()
    {
        if (_templatesLoaded)
            return;
        ReloadTemplateTree();
    }

    private void ReloadTemplateTree()
    {
        _templatesLoaded = true;
        var templates = TemplateService.Discover();
        TemplateTree.Items.Clear();
        _selectedTemplate = null;

        if (templates.Count == 0)
            return;

        foreach (var group in templates.GroupBy(t => t.GroupTitle, StringComparer.CurrentCultureIgnoreCase))
        {
            var parent = new TreeViewItem
            {
                Header = group.Key,
                IsExpanded = true
            };

            foreach (var template in group)
            {
                parent.Items.Add(new TreeViewItem
                {
                    Header = $"{template.Title}  ({template.ListSubtitle})",
                    Tag = template
                });
            }

            TemplateTree.Items.Add(parent);
        }
    }

    private void OnTemplateFoldersClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var cfg = StartCfgReader.Load();
            var folders = new ObservableCollection<string>(
                cfg.ConfigurationTemplatesLocations
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .Select(s => s.Trim()));

            SettingsPathListWindow.Show(this, SettingsPathListKind.TemplateFolders, folders);

            cfg.ConfigurationTemplatesLocations.Clear();
            foreach (var path in folders)
                cfg.ConfigurationTemplatesLocations.Add(path);

            StartCfgWriter.SaveUserCfg(cfg);
            ReloadTemplateTree();
        }
        catch (Exception ex)
        {
            AppMessageWindow.Show(this,
                "Не удалось сохранить каталоги шаблонов:\n" + ex.Message,
                Title);
        }
    }

    private void OnTemplateSelected(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        _selectedTemplate = e.NewValue is TreeViewItem { Tag: TemplateInfo info } ? info : null;
    }

    private void ApplyTemplateDefaults(TemplateInfo template)
    {
        if (string.IsNullOrWhiteSpace(BaseNameBox.Text))
            BaseNameBox.Text = template.Title;

        if (string.IsNullOrWhiteSpace(FilePathBox.Text) && !string.IsNullOrWhiteSpace(template.Destination))
        {
            var root = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "InfoBase");
            FilePathBox.Text = Path.Combine(root, template.Destination.Replace('/', '\\'));
        }
    }

    private void OnConnectKindChanged(object sender, RoutedEventArgs e)
        => UpdateConnectPanels();

    private void UpdateConnectPanels()
    {
        var file = KindFileRadio.IsChecked == true;
        var web = KindWebRadio.IsChecked == true;
        var server = KindServerRadio.IsChecked == true;
        FilePanel.IsEnabled = file;
        WebPanel.IsEnabled = web;
        ServerPanel.IsEnabled = server;
    }

    private int BaseStep()
        => _scenario switch
        {
            Scenario.NewFromTemplate => 2,
            Scenario.NewEmpty => 2,
            Scenario.FromLink when _linkPickStep => 2,
            _ => 1
        };

    private void OnNewKindChanged(object sender, RoutedEventArgs e)
        => UpdateTemplatePickerVisibility();

    private void UpdateTemplatePickerVisibility()
    {
        // Always laid out (like Connect panels): toggle IsEnabled so radios don't jump.
        var enabled = ChoiceTemplateRadio.IsChecked == true;
        TemplatePickerPanel.IsEnabled = enabled;
        if (!enabled)
        {
            _selectedTemplate = null;
            return;
        }

        EnsureTemplateTreeLoaded();
        _selectedTemplate = TemplateTree.SelectedItem is TreeViewItem { Tag: TemplateInfo info }
            ? info
            : null;
    }

    private void OnOpenFilePathClick(object sender, RoutedEventArgs e)
        => ShellReveal.OpenPath(this, FilePathBox.Text);

    private void OnBrowseFileClick(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = _scenario is Scenario.NewEmpty or Scenario.NewFromTemplate
                ? "Каталог для новой информационной базы"
                : "Каталог информационной базы"
        };
        if (!string.IsNullOrWhiteSpace(FilePathBox.Text))
            dlg.InitialDirectory = FilePathBox.Text.Trim();

        if (dlg.ShowDialog(this) == true)
            FilePathBox.Text = dlg.FolderName;
    }

    private void OnDoneClick(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_scenario == Scenario.Group)
            {
                if (!_prefs.DisplayAsTree)
                {
                    AppMessageWindow.Show(this,
                        "Создание группы доступно только при отображении списка в виде дерева.",
                        Title);
                    return;
                }

                if (!TryAddGroup())
                    return;
            }
            else
            {
                if (!TryAddBase())
                    return;
            }

            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            AppMessageWindow.Show(this, "Ошибка:\n" + ex.Message, Title);
        }
    }

    private bool TryAddGroup()
    {
        var name = GroupNameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            AppMessageWindow.Show(this, "Укажите наименование группы.", Title);
            GroupNameBox.Focus();
            return false;
        }

        if (IbasesStore.IsNameTaken(name))
        {
            AppMessageWindow.Show(this, IbasesStore.DuplicateNameMessage, Title);
            GroupNameBox.Focus();
            return false;
        }

        var parent = NormalizeFolder(GetTagString(GroupParentBox));
        var id = IbasesStore.TryAddGroup(name, parent);
        if (id == null)
        {
            AppMessageWindow.Show(this,
                "Не удалось создать группу (проверьте имя и родительскую группу).",
                Title);
            return false;
        }

        CreatedId = id;
        return true;
    }

    private bool TryAddBase()
    {
        // Duplicate Connect was already confirmed on «Далее»; do not ask again.
        if (!ValidateBasePage(askDuplicateConnect: false))
        {
            ShowStep(BaseStep());
            return false;
        }

        if (!TryBuildConnect(out var connect, out _))
        {
            ShowStep(BaseStep());
            return false;
        }

        var name = BaseNameBox.Text.Trim();

        if (_scenario == Scenario.NewEmpty)
        {
            var (ok, error) = InfoBaseCreator.CreateEmptyFile(FilePathBox.Text.Trim(), _prefs);
            if (!ok)
            {
                AppMessageWindow.Show(this, error ?? "Не удалось создать информационную базу.", Title);
                ShowStep(BaseStep());
                return false;
            }

            _prefs.Save();
        }
        else if (_scenario == Scenario.NewFromTemplate)
        {
            if (_selectedTemplate == null)
            {
                AppMessageWindow.Show(this, "Выберите шаблон конфигурации или демобазы.", Title);
                ShowStep(1);
                return false;
            }

            Cursor = System.Windows.Input.Cursors.Wait;
            try
            {
                var (ok, error) = InfoBaseCreator.CreateFromTemplate(
                    FilePathBox.Text.Trim(),
                    _selectedTemplate.SourcePath,
                    _prefs);
                if (!ok)
                {
                    AppMessageWindow.Show(this, error ?? "Не удалось создать информационную базу из шаблона.", Title);
                    ShowStep(BaseStep());
                    return false;
                }
            }
            finally
            {
                Cursor = null;
            }

            _prefs.Save();
        }

        var folder = NormalizeFolder(GetTagString(BaseFolderBox));
        var app = ReadAppMode();
        var wa = WaPromptRadio.IsChecked == true ? "0" : "1";
        var version = VersionBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(version))
            version = "8.3";

        var id = IbasesStore.TryAddBase(name, connect, folder, section =>
        {
            if (_scenario == Scenario.FromLink && _linkSource != null)
                IbasesStore.CopyLinkSourceKeys(_linkSource, section);

            section.Set("App", V8iSection.FormatApp(app));
            section.Set("WA", wa);
            section.Set("Version", version);
        });

        if (id == null)
        {
            AppMessageWindow.Show(this,
                "Не удалось добавить базу в список (проверьте имя, Connect и группу).",
                Title);
            return false;
        }

        var comment = CommentBox.Text.Trim();
        var comments = _prefs.Comments ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(comment))
            comments.Remove(id);
        else
            comments[id] = comment;
        _prefs.SetBaseIconKey(id, _iconKey);
        _prefs.Save();

        CreatedId = id;
        return true;
    }

    /// <summary>
    /// Stock-style checks for the location step: empty fields, unique name, optional Connect confirm.
    /// </summary>
    private bool ValidateBasePage(bool askDuplicateConnect)
    {
        if (string.IsNullOrWhiteSpace(BaseNameBox.Text))
        {
            AppMessageWindow.Show(this, "Укажите наименование информационной базы.", Title);
            BaseNameBox.Focus();
            return false;
        }

        var name = BaseNameBox.Text.Trim();
        if (IbasesStore.IsNameTaken(name))
        {
            AppMessageWindow.Show(this, IbasesStore.DuplicateNameMessage, Title);
            BaseNameBox.Focus();
            return false;
        }

        if (!TryBuildConnect(out var connect, out var error))
        {
            AppMessageWindow.Show(this, error, Title);
            return false;
        }

        if (askDuplicateConnect)
        {
            var existingByConnect = IbasesStore.FindNameByConnect(connect);
            if (existingByConnect != null
                && !AppConfirmWindow.Confirm(
                    this,
                    IbasesStore.FormatDuplicateConnectMessage(existingByConnect),
                    Title))
                return false;
        }

        return true;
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
                error = "Укажите адрес информационной базы (ws).";
                WebUrlBox.Focus();
                return false;
            }

            connect = ConnectInfo.FormatWeb(url);
            return true;
        }

        if (KindServerRadio.IsChecked == true)
        {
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

        error = "Выберите тип расположения информационной базы.";
        return false;
    }

    private ClientAppMode ReadAppMode()
    {
        if (AppThinRadio.IsChecked == true) return ClientAppMode.ThinClient;
        if (AppThickRadio.IsChecked == true) return ClientAppMode.ThickClient;
        if (AppWebRadio.IsChecked == true) return ClientAppMode.WebClient;
        return ClientAppMode.Auto;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private static void FillFolderChoices(ComboBox box, string currentFolder)
    {
        box.Items.Clear();
        var current = NormalizeFolder(currentFolder);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var choice in IbasesStore.ListFolderChoices())
        {
            if (!seen.Add(choice.Path)) continue;
            AddCombo(box, choice.Path, choice.Display);
        }

        if (seen.Add(current))
            AddCombo(box, current, current == "/" ? "Корень списка" : current);

        SelectTag(box, current);
    }

    private static void AddCombo(ComboBox box, object tag, string text)
        => box.Items.Add(new ComboBoxItem { Content = text, Tag = tag });

    private static void SelectTag(ComboBox box, object tag)
    {
        foreach (var item in box.Items.OfType<ComboBoxItem>())
        {
            if (Equals(item.Tag, tag)
                || (item.Tag is string a && tag is string b
                    && a.Equals(b, StringComparison.OrdinalIgnoreCase)))
            {
                box.SelectedItem = item;
                return;
            }
        }

        if (box.Items.Count > 0)
            box.SelectedIndex = 0;
    }

    private static string GetTagString(ComboBox box)
        => box.SelectedItem is ComboBoxItem { Tag: string s } ? s : "/";

    private static string NormalizeFolder(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return "/";
        var p = folder.Replace('\\', '/').Trim();
        if (!p.StartsWith('/')) p = "/" + p;
        if (p.Length > 1) p = p.TrimEnd('/');
        return p;
    }
}
