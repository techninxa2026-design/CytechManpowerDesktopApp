using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Microsoft.Win32;
using Cytech.Manpower.Core;

namespace Cytech.Manpower.Desktop;

internal static class Ui
{
    public static readonly Brush Ink = Brush("#152D38"), Muted = Brush("#5C727D"), Accent = Brush("#087F78"),
        Dark = Brush("#112E3B"), Dark2 = Brush("#1C414D"), Paper = Brush("#F1F6F6"), White = Brushes.White,
        Line = Brush("#D9E5E6"), Danger = Brush("#B43B44");
    public static SolidColorBrush Brush(string color) => new((Color)ColorConverter.ConvertFromString(color));
    public static TextBlock Text(string text, double size = 14, Brush? color = null, bool bold = false) =>
        new() { Text = text, FontSize = size, Foreground = color ?? Ink, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    public static StackPanel Stack(params UIElement[] elements)
    {
        var result = new StackPanel();
        foreach (var item in elements) result.Children.Add(item);
        return result;
    }
    public static WrapPanel Row(params UIElement[] elements)
    {
        var result = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 8) };
        foreach (var item in elements) result.Children.Add(item);
        return result;
    }
    public static Border Card(UIElement child, Brush? background = null) =>
        new() { Child = child, Background = background ?? White, BorderBrush = Line, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Padding = new Thickness(20), Margin = new Thickness(0, 0, 0, 14) };
    public static Button Button(string text, Action click, bool primary = false, bool danger = false)
    {
        var b = new Button { Content = text, Padding = new Thickness(14, 9, 14, 9), Margin = new Thickness(0, 0, 8, 6),
            MinHeight = 36, BorderThickness = new Thickness(1), Background = danger ? Danger : primary ? Accent : White,
            Foreground = primary || danger ? White : Ink, BorderBrush = danger ? Danger : primary ? Accent : Line,
            Cursor = System.Windows.Input.Cursors.Hand, FontWeight = FontWeights.SemiBold };
        b.Click += (_, _) => click();
        return b;
    }
    public static TextBox Input(string value = "", bool multiline = false) =>
        new() { Text = value, MinHeight = multiline ? 76 : 36, Padding = new Thickness(10, 7, 10, 7),
            Background = White, BorderBrush = Line, BorderThickness = new Thickness(1), Foreground = Ink,
            TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap, AcceptsReturn = multiline,
            VerticalScrollBarVisibility = multiline ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled };
    public static PasswordBox Password() => new() { MinHeight = 36, Padding = new Thickness(10, 7, 10, 7), BorderBrush = Line };
    public static ComboBox Combo(IEnumerable<Choice> choices, string selected = "", bool allowBlank = false)
    {
        var options = choices.ToList();
        if (allowBlank) options.Insert(0, new Choice("", "— Select —"));
        var cb = new ComboBox { ItemsSource = options, DisplayMemberPath = nameof(Choice.Label), SelectedValuePath = nameof(Choice.Id),
            MinHeight = 36, Padding = new Thickness(8, 5, 8, 5), BorderBrush = Line };
        cb.SelectedValue = selected;
        if (cb.SelectedIndex < 0 && options.Count > 0) cb.SelectedIndex = 0;
        return cb;
    }
    public static string Value(this ComboBox c) => c.SelectedValue as string ?? "";
    public static DatePicker Date(string value = "") => new()
    { SelectedDate = DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
        ? d : DateTime.Today, MinHeight = 36, Padding = new Thickness(6) };
    public static string Value(this DatePicker d) => d.SelectedDate.HasValue ? Json.Day(d.SelectedDate.Value) : "";
    public static Choice[] Choices(params string[] v) => v.Select(x => new Choice(x, x)).ToArray();
    public static string Req(string v, string name)
    {
        if (string.IsNullOrWhiteSpace(v)) throw new InvalidOperationException($"Enter {name}.");
        return v.Trim();
    }
    public static decimal Number(string v, string name, decimal min = 0, decimal max = 1000000)
    {
        if (!decimal.TryParse(v, NumberStyles.Number, CultureInfo.InvariantCulture, out var n) || n < min || n > max)
            throw new InvalidOperationException($"Enter a valid {name} ({min}–{max}). Use a dot for decimals.");
        return n;
    }
    public static int Integer(string v, string name, int min = 0, int max = 1000000)
    {
        if (!int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) || n < min || n > max)
            throw new InvalidOperationException($"Enter a whole number for {name} ({min}–{max}).");
        return n;
    }
    public static string? Optional(string str) => string.IsNullOrWhiteSpace(str) ? null : str.Trim();
    public static void Space(StackPanel panel, double h = 10) => panel.Children.Add(new Border { Height = h });
    public static string File(string filter)
    {
        var picker = new OpenFileDialog { Filter = filter, CheckFileExists = true, Multiselect = false };
        return picker.ShowDialog() == true ? picker.FileName : "";
    }
    public const string ImageFilter = "Images (*.jpg;*.jpeg;*.png;*.webp)|*.jpg;*.jpeg;*.png;*.webp";
    public const string DocumentFilter = "Documents and images|*.pdf;*.doc;*.docx;*.txt;*.png;*.jpg;*.jpeg";
}
internal sealed record Choice(string Id, string Label);
internal sealed record RowData(JsonElement Item, string[] Cells);

internal sealed class TableView : StackPanel
{
    private readonly ListView list;
    private readonly TextBox search;
    private RowData[] all = [];
    public JsonElement Selected => (list.SelectedItem as RowData)?.Item ?? default;
    public JsonElement RequireSelection() => Selected.Exists() ? Selected : throw new InvalidOperationException("Select a row first.");
    public TableView(string[] headers, IEnumerable<RowData> rows, double height = 330)
    {
        var searchLabel = Ui.Text("Filter loaded records", 12, Ui.Muted);
        search = Ui.Input(); search.Margin = new Thickness(0, 4, 0, 8); search.MaxWidth = 400;
        search.HorizontalAlignment = HorizontalAlignment.Left; search.Width = 310;
        Children.Add(searchLabel); Children.Add(search);
        var view = new GridView { AllowsColumnReorder = true };
        for (var i = 0; i < headers.Length; i++)
            view.Columns.Add(new GridViewColumn { Header = headers[i], DisplayMemberBinding = new Binding($"Cells[{i}]"),
                Width = headers.Length > 5 ? 145 : 185 });
        list = new ListView { View = view, Height = height, BorderBrush = Ui.Line, Background = Ui.White, Foreground = Ui.Ink };
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Auto);
        VirtualizingPanel.SetIsVirtualizing(list, true);
        Children.Add(list);
        search.TextChanged += (_, _) => Apply();
        SetRows(rows);
    }
    public void SetRows(IEnumerable<RowData> rows)
    {
        all = rows.ToArray();
        Apply();
    }
    private void Apply()
    {
        var previous = Selected.S("id");
        var query = search.Text.Trim();
        var filtered = all.Where(r => query.Length == 0 || r.Cells.Any(c => c.Contains(query, StringComparison.OrdinalIgnoreCase))).ToArray();
        list.ItemsSource = filtered;
        if (previous != "") list.SelectedItem = filtered.FirstOrDefault(r => r.Item.S("id") == previous);
    }
}
internal sealed class MultiPicker : StackPanel
{
    private readonly Dictionary<string, CheckBox> items = new();
    public MultiPicker(IEnumerable<Choice> choices, IEnumerable<string>? selected = null)
    {
        var checkedIds = (selected ?? []).ToHashSet();
        var inner = new StackPanel();
        foreach (var choice in choices)
        {
            var check = new CheckBox { Content = choice.Label, IsChecked = checkedIds.Contains(choice.Id), Margin = new Thickness(3, 5, 3, 5) };
            inner.Children.Add(check); items[choice.Id] = check;
        }
        var scroll = new ScrollViewer { Content = inner, MaxHeight = 185, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Children.Add(Ui.Row(Ui.Button("Select all", () => { foreach (var x in items.Values) x.IsChecked = true; }),
            Ui.Button("Clear", () => { foreach (var x in items.Values) x.IsChecked = false; })));
        Children.Add(new Border { BorderBrush = Ui.Line, BorderThickness = new Thickness(1), Padding = new Thickness(8), Child = scroll });
        if (items.Count == 0) Children.Add(Ui.Text("No eligible records.", 12, Ui.Muted));
    }
    public string[] Values => items.Where(x => x.Value.IsChecked == true).Select(x => x.Key).ToArray();
}
internal sealed class FormDialog : Window
{
    private readonly StackPanel fields = new();
    private readonly TextBlock feedback = Ui.Text("", 13, Ui.Danger);
    private Func<string?>? validate;
    public FormDialog(Window owner, string title, string description = "", string submit = "Save", double width = 590)
    {
        Owner = owner; Title = title; Width = width; MaxHeight = Math.Max(380, owner.ActualHeight - 35);
        SizeToContent = SizeToContent.Height; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.CanResize; Background = Ui.Paper; FontFamily = new FontFamily("Segoe UI"); FontSize = 14;
        var root = new DockPanel { Margin = new Thickness(24) };
        var top = Ui.Stack(Ui.Text(title, 23, Ui.Ink, true), Ui.Text(description, 13, Ui.Muted));
        top.Margin = new Thickness(0, 0, 0, 14); DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
        var save = Ui.Button(submit, () =>
        {
            try
            {
                var error = validate?.Invoke();
                if (!string.IsNullOrEmpty(error)) { feedback.Text = error; return; }
                DialogResult = true;
            }
            catch (Exception ex) { feedback.Text = ex.Message; }
        }, true);
        var cancel = Ui.Button("Cancel", () => DialogResult = false);
        cancel.IsCancel = true;
        var footer = Ui.Stack(feedback, Ui.Row(save, cancel)); DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        root.Children.Add(new ScrollViewer { Content = fields, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = root;
    }
    public T Field<T>(string label, T control) where T : UIElement
    {
        var text = Ui.Text(label, 13, Ui.Ink, true); text.Margin = new Thickness(0, 8, 0, 5);
        fields.Children.Add(text); fields.Children.Add(control); return control;
    }
    public TextBox TextField(string label, string value = "", bool multiline = false) => Field(label, Ui.Input(value, multiline));
    public ComboBox ChoiceField(string label, IEnumerable<Choice> choices, string selected = "", bool blank = false) =>
        Field(label, Ui.Combo(choices, selected, blank));
    public MultiPicker Pick(string label, IEnumerable<Choice> choices, IEnumerable<string>? selected = null) => Field(label, new MultiPicker(choices, selected));
    public TextBox FileField(string label, string filter)
    {
        var input = Ui.Input(); input.IsReadOnly = true;
        var panel = new DockPanel(); var button = Ui.Button("Browse…", () => { var path = Ui.File(filter); if (path != "") input.Text = path; });
        DockPanel.SetDock(button, Dock.Right); panel.Children.Add(button); panel.Children.Add(input);
        Field(label, panel); return input;
    }
    public void Info(string text) => fields.Children.Add(Ui.Text(text, 12, Ui.Muted));
    public bool Confirm(Func<string?>? check = null) { validate = check; return ShowDialog() == true; }
}
