using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using VSEvolutionHelper.Core;

namespace VSEvolutionHelper.UI
{
    /// <summary>
    /// The player's priority picks (items and evolutions to always take), kept in the settings file so the mod can
    /// read them too: the default list, and stage profiles that replace it on their stage. Changes save right away and
    /// raise <see cref="Changed"/> (on the UI thread).
    /// </summary>
    public static class PriorityStore
    {
        private static Settings _settings;
        private static string _stage;

        internal static event Action Changed;

        internal static void Init(Settings settings)
        {
            _settings = settings;
            if (_settings.Priorities == null) _settings.Priorities = new List<string>();
            if (_settings.StageProfiles == null) _settings.StageProfiles = new Dictionary<string, List<string>>();
            foreach (var key in new List<string>(_settings.StageProfiles.Keys))
                if (_settings.StageProfiles[key] == null) _settings.StageProfiles[key] = new List<string>();
        }

        /// <summary>The stage being played (its id), or null outside a run. Picks which list is in use.</summary>
        internal static void SetStage(string stageId)
        {
            if (stageId == _stage) return;
            var before = ActiveProfile;
            _stage = stageId;
            if (ActiveProfile != before) Changed?.Invoke();
        }

        /// <summary>The stage profile in use right now (a stage id), or null for the default picks.</summary>
        internal static string ActiveProfile => _stage != null && _settings?.StageProfiles != null && _settings.StageProfiles.ContainsKey(_stage) ? _stage : null;

        /// <summary>Stage ids with a profile of their own.</summary>
        internal static IReadOnlyList<string> Profiles => _settings?.StageProfiles == null ? new string[0] : new List<string>(_settings.StageProfiles.Keys);

        /// <summary>The picks in use right now: the current stage's profile, else the default ones.</summary>
        internal static IReadOnlyList<string> Ids => IdsOf(ActiveProfile);

        /// <summary>The picks of a stage profile, or the default ones for null.</summary>
        internal static IReadOnlyList<string> IdsOf(string profile) => List(profile) ?? (IReadOnlyList<string>)new string[0];

        internal static bool IsPriority(string id) => id != null && Ids.Contains(id);

        private static List<string> List(string profile)
        {
            if (_settings == null) return null;
            if (profile == null) return _settings.Priorities;
            return _settings.StageProfiles.TryGetValue(profile, out var list) ? list : null;
        }

        internal static void Toggle(string id)
        {
            var list = List(ActiveProfile);
            if (id == null || list == null) return;
            if (!list.Remove(id)) list.Add(id);
            Save(ActiveProfile);
        }

        internal static void Add(string id) => Add(ActiveProfile, id);
        internal static void Remove(string id) => Remove(ActiveProfile, id);

        internal static void Add(string profile, string id)
        {
            var list = List(profile);
            if (id == null || list == null || list.Contains(id)) return;
            list.Add(id);
            Save(profile);
        }

        internal static void Remove(string profile, string id)
        {
            var list = List(profile);
            if (id == null || list == null || !list.Remove(id)) return;
            Save(profile);
        }

        /// <summary>A new profile for a stage, starting as a copy of the default picks.</summary>
        internal static void CreateProfile(string stageId)
        {
            if (_settings == null || string.IsNullOrEmpty(stageId) || _settings.StageProfiles.ContainsKey(stageId)) return;
            _settings.StageProfiles[stageId] = new List<string>(_settings.Priorities);
            Save(stageId);
        }

        internal static void DeleteProfile(string stageId)
        {
            if (_settings == null || stageId == null || !_settings.StageProfiles.Remove(stageId)) return;
            _settings.Save();
            Log.Info($"Priority picks: removed the {stageId} profile");
            Changed?.Invoke();
        }

        private static void Save(string profile)
        {
            _settings.Save();
            var list = List(profile);
            Log.Info("Priority picks" + (profile != null ? $" ({profile} profile)" : "") + ": " + (list == null || list.Count == 0 ? "none" : string.Join(", ", list)));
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
        /// <summary>Gold; red when sealed items keep you from getting it.</summary>
        public System.Windows.Media.Brush BorderBrush { get; set; } = Palette.Gold;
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
