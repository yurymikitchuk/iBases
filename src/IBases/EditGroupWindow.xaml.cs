using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using IBases.Models;
using IBases.Services;

namespace IBases;

public partial class EditGroupWindow : Window
{
    private readonly string _id;
    private readonly string _selfPath;
    private readonly UiPrefs _prefs;

    public EditGroupWindow(BaseNode group, UiPrefs prefs)
    {
        if (!group.IsGroup || group.IsExternal)
            throw new ArgumentException("Редактируются только локальные группы.");

        _id = group.Id;
        _selfPath = NormalizeFolderPath(group.GroupPath);
        _prefs = prefs;
        InitializeComponent();
        DialogWindow.SuppressStartupFlash(this);
        NameBox.Text = group.Title;
        CommentBox.Text = group.Comment;
        FillParentChoices(group.Folder);
        UpdateDoneEnabled();
    }

    private void FillParentChoices(string currentFolder)
    {
        ParentFolderBox.Items.Clear();
        var current = NormalizeFolderPath(currentFolder);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var choice in IbasesStore.ListFolderChoices())
        {
            if (IsSelfOrDescendant(choice.Path))
                continue;
            if (!seen.Add(choice.Path))
                continue;
            AddCombo(ParentFolderBox, choice.Path, choice.Display);
        }

        if (!IsSelfOrDescendant(current) && seen.Add(current))
            AddCombo(ParentFolderBox, current, current == "/" ? "Корень списка" : current);

        SelectTag(ParentFolderBox, current);
    }

    private bool IsSelfOrDescendant(string path)
    {
        if (string.IsNullOrWhiteSpace(_selfPath) || _selfPath == "/")
            return false;
        var p = NormalizeFolderPath(path);
        return p.Equals(_selfPath, StringComparison.OrdinalIgnoreCase)
               || p.StartsWith(_selfPath + "/", StringComparison.OrdinalIgnoreCase);
    }

    private static void AddCombo(ComboBox box, object tag, string text)
        => box.Items.Add(new ComboBoxItem { Content = text, Tag = tag });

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

    private static string GetTagString(ComboBox box)
    {
        if (box.SelectedItem is ComboBoxItem { Tag: string value })
            return value;
        return "/";
    }

    private static string NormalizeFolderPath(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return "/";
        var p = folder.Replace('\\', '/').Trim();
        if (!p.StartsWith('/')) p = "/" + p;
        if (p.Length > 1) p = p.TrimEnd('/');
        return p;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        NameBox.Focus();
        Keyboard.Focus(NameBox);
        NameBox.SelectAll();
    }

    private void OnNameChanged(object sender, TextChangedEventArgs e)
        => UpdateDoneEnabled();

    private void UpdateDoneEnabled()
        => DoneButton.IsEnabled = !string.IsNullOrWhiteSpace(NameBox.Text);

    private void OnDoneClick(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
            return;

        if (IbasesStore.IsNameTaken(name, _id))
        {
            AppMessageWindow.Show(this, IbasesStore.DuplicateNameMessage, Title);
            NameBox.Focus();
            return;
        }

        var parent = NormalizeFolderPath(GetTagString(ParentFolderBox));
        if (IsSelfOrDescendant(parent))
        {
            AppMessageWindow.Show(this,
                "Нельзя поместить группу внутрь самой себя или своей подгруппы.",
                Title);
            return;
        }

        var comment = CommentBox.Text.Trim();

        try
        {
            if (!IbasesStore.TryUpdateGroup(_id, name, parent))
            {
                AppMessageWindow.Show(this,
                    "Не удалось сохранить: группа не найдена, внешняя, или недопустимый родитель.",
                    Title);
                return;
            }

            var comments = _prefs.Comments ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(comment))
                comments.Remove(_id);
            else
                comments[_id] = comment;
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

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
