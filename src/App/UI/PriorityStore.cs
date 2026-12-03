using System;
using System.Collections.Generic;
using System.Windows.Input;
using VSEvolutionHelper.Core;

namespace VSEvolutionHelper.UI
{
    /// <summary>
    /// The player's priority picks (items and evolutions to always take), kept in the settings file so the mod can
    /// read them too. Changes save right away and raise <see cref="Changed"/> (on the UI thread).
    /// </summary>
    public static class PriorityStore
    {
        private static Settings _settings;

        internal static event Action Changed;

        internal static void Init(Settings settings)
        {
            _settings = settings;
            if (_settings.Priorities == null) _settings.Priorities = new List<string>();
        }

        internal static IReadOnlyList<string> Ids => _settings?.Priorities ?? (IReadOnlyList<string>)new string[0];

        internal static bool IsPriority(string id) => id != null && _settings?.Priorities != null && _settings.Priorities.Contains(id);

        internal static void Toggle(string id)
        {
            if (id == null || _settings == null) return;
            if (!_settings.Priorities.Remove(id)) _settings.Priorities.Add(id);
            Save();
        }

        internal static void Add(string id)
        {
            if (id == null || _settings == null || _settings.Priorities.Contains(id)) return;
            _settings.Priorities.Add(id);
            Save();
        }

        internal static void Remove(string id)
        {
            if (id == null || _settings == null || !_settings.Priorities.Remove(id)) return;
            Save();
        }

        private static void Save()
        {
            _settings.Save();
            Log.Info("Priority picks: " + (_settings.Priorities.Count == 0 ? "none" : string.Join(", ", _settings.Priorities)));
            Changed?.Invoke();
        }

        /// <summary>For right-click menus on item chips: the parameter is the item id.</summary>
        public static readonly ICommand ToggleCommand = new RelayCommand(p => Toggle(p as string));
    }

    /// <summary>A priority pick in the Live tab's list, or a search suggestion.</summary>
    internal sealed class PriorityItemVM
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public System.Windows.Media.ImageSource Icon { get; set; }
        public string Kind { get; set; }
        public string ToolTip { get; set; }
        public double Width { get; set; } = double.NaN;
        /// <summary>Faded and struck through when it can't be made anymore this run.</summary>
        public double Opacity { get; set; } = 1.0;
        public System.Windows.TextDecorationCollection Decorations { get; set; }
    }

    /// <summary>
    /// A command that can always run. On .NET Framework a menu item asks CanExecute once, when the menu is built and
    /// its CommandParameter binding has no data yet, and doesn't ask again when the parameter arrives. So any check
    /// on the parameter would leave the item disabled for good: check it in the action instead.
    /// </summary>
    internal sealed class RelayCommand : ICommand
    {
        private readonly Action<object> _run;

        public RelayCommand(Action<object> run) => _run = run;

        public event EventHandler CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object parameter) => true;
        public void Execute(object parameter) => _run(parameter);
    }
}
