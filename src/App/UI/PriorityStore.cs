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
        public static readonly ICommand ToggleCommand = new RelayCommand(p => Toggle(p as string), p => p is string);
    }

    /// <summary>A priority pick in the Live tab's list, or a search suggestion.</summary>
    internal sealed class PriorityItemVM
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public System.Windows.Media.ImageSource Icon { get; set; }
        public string Kind { get; set; }
        public string ToolTip { get; set; }
    }

    internal sealed class RelayCommand : ICommand
    {
        private readonly Action<object> _run;
        private readonly Func<object, bool> _can;

        public RelayCommand(Action<object> run, Func<object, bool> can = null)
        {
            _run = run;
            _can = can;
        }

        public event EventHandler CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object parameter) => _can == null || _can(parameter);
        public void Execute(object parameter) => _run(parameter);
    }
}
