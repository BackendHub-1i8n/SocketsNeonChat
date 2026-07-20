// Stubs de Spectre.Console para compilación sin acceso a NuGet
// En producción, reemplazar con: <PackageReference Include="Spectre.Console" Version="0.49.1" />
#if STUB_SPECTRE
namespace Spectre.Console
{
    public enum Color { Cyan1, Magenta1, Lime, Yellow, Gold1, Red, White, Grey }
    public enum Decoration { Bold }
    public class Style {
        public Style(Color? c = null, Decoration? d = null) {}
        public static Style Plain => new();
    }
    public partial class Markup : IRenderable { 
        public Markup(string s) {}
        public static string Escape(string text) => 
            text?.Replace("[", "[[").Replace("]", "]]") ?? "";
    }
    public class Text : IRenderable { public Text(string s) {} }
    public interface IRenderable {}
    public class Panel : IRenderable {
        public Panel(IRenderable content) {}
        public PanelHeader? Header { get; set; }
        public BoxBorder Border { get; set; }
        public Style? BorderStyle { get; set; }
        public Padding? Padding { get; set; }
    }
    public struct Padding { public Padding(int l, int t) {} }
    public class PanelHeader { public PanelHeader(string s) {} }
    public enum BoxBorder { Double, Rounded, Square }
    public class Table : IRenderable {
        public Table Border(TableBorder b) => this;
        public Table BorderStyle(Style s) => this;
        public Table NoBorder() => this;
        public Table HideHeaders() => this;
        public Table Centered() => this;
        public Table AddColumn(TableColumn c) => this;
        public Table AddRow(params string[] cells) => this;
    }
    public enum TableBorder { Rounded, Square }
    public class TableColumn { 
        public TableColumn(string s) {}
        public TableColumn Width(int w) => this;
        public TableColumn Centered() => this;
    }
    public class Columns : IRenderable { public Columns(params IRenderable[] items) {} }
    public class Rows : IRenderable { 
        public Rows(IEnumerable<IRenderable> items) {}
        public Rows(params IRenderable[] items) {}
    }
    public class Rule : IRenderable { public Rule(string s) {} public Style? Style { get; set; } }
    public class FigletText : IRenderable { 
        public FigletText(string s) {}
        public FigletText Color(Color c) => this;
        public FigletText Centered() => this;
    }
    public static class AnsiConsole {
        public static void Clear() {}
        public static void Write(IRenderable r) {}
        public static void MarkupLine(string s) { global::System.Console.WriteLine(StripMarkup(s)); }
        public static void Markup(string s) { global::System.Console.Write(StripMarkup(s)); }
        public static void WriteLine() => global::System.Console.WriteLine();
        public static T Ask<T>(string prompt, T defaultVal = default!) {
            global::System.Console.Write(StripMarkup(prompt) + " ");
            var input = global::System.Console.ReadLine();
            if (string.IsNullOrEmpty(input)) return defaultVal;
            try { return (T)global::System.Convert.ChangeType(input, typeof(T)); }
            catch { return defaultVal; }
        }
        public static bool Confirm(string prompt, bool def = false) {
            global::System.Console.Write(StripMarkup(prompt) + $" [{(def ? "Y/n" : "y/N")}]: ");
            var key = global::System.Console.ReadLine()?.Trim().ToLower();
            return string.IsNullOrEmpty(key) ? def : key == "y" || key == "yes";
        }
        public static T Prompt<T>(SelectionPrompt<T> p) where T : notnull => 
            p.GetSelection();
        public static StatusContext Status() => new();
        public static LiveDisplay Live(IRenderable r) => new();
        private static string StripMarkup(string s) => 
            global::System.Text.RegularExpressions.Regex.Replace(s ?? "", @"\[/?[^\]]*\]", "");
    }
    public class StatusContext {
        public StatusContext Spinner(object s) => this;
        public StatusContext SpinnerStyle(Style s) => this;
        public async Task StartAsync(string s, Func<StatusContextInner, Task> action) {
            global::System.Console.WriteLine(global::System.Text.RegularExpressions.Regex.Replace(s, @"\[/?[^\]]*\]", ""));
            await action(new StatusContextInner());
        }
    }
    public class StatusContextInner { 
        public void Status(string s) => global::System.Console.WriteLine(
            global::System.Text.RegularExpressions.Regex.Replace(s, @"\[/?[^\]]*\]", ""));
    }
    public static class Spinner { 
        public static class Known { 
            public static object Dots12 => new object(); 
            public static object BouncingBar => new object();
        }
    }
    public class SelectionPrompt<T> where T : notnull {
        private readonly List<T> _choices = new();
        private string _title = "";
        public SelectionPrompt<T> Title(string s) { _title = s; return this; }
        public SelectionPrompt<T> HighlightStyle(Style s) => this;
        public SelectionPrompt<T> AddChoices(params T[] items) { _choices.AddRange(items); return this; }
        public T GetSelection() {
            global::System.Console.WriteLine(_title);
            for (int i = 0; i < _choices.Count; i++)
                global::System.Console.WriteLine($"  {i+1}. {_choices[i]}");
            global::System.Console.Write("Selección: ");
            if (int.TryParse(global::System.Console.ReadLine(), out int idx) && idx >= 1 && idx <= _choices.Count)
                return _choices[idx - 1];
            return _choices[0];
        }
    }
    public enum VerticalOverflow { Ellipsis }
    public class LiveContext { public void UpdateTarget(IRenderable r) {} }
    public class LiveDisplay {
        public LiveDisplay AutoClear(bool b) => this;
        public LiveDisplay Overflow(VerticalOverflow o) => this;
        public async Task StartAsync(Func<LiveContext, Task> action) => await action(new LiveContext());
    }
}
#endif
