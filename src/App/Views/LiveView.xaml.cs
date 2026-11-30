using System.Linq;
using System.Windows;
using System.Windows.Controls;
using EvolutionHelper.Shared;
using VSEvolutionHelper.Core;
using VSEvolutionHelper.UI;

namespace VSEvolutionHelper.Views
{
    /// <summary>The current run: level-up choices, evolutions in reach, and what you hold.</summary>
    public partial class LiveView : UserControl
    {
        private AppController _app;

        public LiveView() { InitializeComponent(); }

        internal void Attach(AppController app)
        {
            _app = app;
            app.Session.Changed += change => { if ((change & (SessionChange.State | SessionChange.Catalog | SessionChange.Connection)) != 0) Render(); };
            app.Changed += () => { if (!_app.Session.Connected) Render(); };
            Render();
        }

        private void Render()
        {
            var session = _app.Session;
            var status = _app.Status;

            if (!session.Connected)
            {
                if (!status.GameFound) ShowStatus("Vampire Survivors wasn't found", "Open the Setup tab to point this app at the game.");
                else if (!status.Installed) ShowStatus("One-time setup", "Open the Setup tab and click Install. Then press Play.");
                else if (!status.Enabled) ShowStatus("The mod is disabled", "Enable it on the Setup tab, then press Play.");
                else if (status.GameRunning) ShowStatus("Waiting for the game…", "The game is starting. This page connects as soon as the mod loads (the very first start can take a few minutes).");
                else ShowStatus("Ready when you are", "Press Play. During a run, this page shows your build, the evolutions you can make, and what each level-up choice is worth.");
                return;
            }
            if (session.Index == null || session.Index.IsEmpty) { ShowStatus("Reading game data…", "This takes a moment after the game starts."); return; }
            var state = session.State;
            if (state == null || !state.InRun) { ShowStatus("Connected to the game", "Start a run. Your build and evolutions show up here."); return; }

            StatusPanel.Visibility = Visibility.Collapsed;
            RunPanel.Visibility = Visibility.Visible;

            var idx = session.Index;
            var held = EvolutionLogic.HeldMap(state.Held);
            var availability = session.Availability();

            CharacterText.Text = string.IsNullOrEmpty(state.Character) ? "" : "Playing as " + state.Character;
            CharacterText.Visibility = string.IsNullOrEmpty(state.Character) ? Visibility.Collapsed : Visibility.Visible;

            bool choosing = state.LevelUpOpen && state.Offered != null && state.Offered.Count > 0;
            ChoicesPanel.Visibility = choosing ? Visibility.Visible : Visibility.Collapsed;
            Choices.ItemsSource = choosing ? state.Offered.Select(o => Vm.Option(idx, o, held, availability)).ToList() : null;

            var reach = EvolutionLogic.InReach(idx, held, availability);
            InReach.ItemsSource = reach.Select(v => Vm.Recipe(v, live: true, showMeta: false)).ToList();
            NoneInReach.Visibility = reach.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            var heldItems = state.Held ?? new System.Collections.Generic.List<HeldItem>();
            var weapons = heldItems.Where(h => !idx.IsPassive(h.Id)).Select(h => Vm.Held(idx, h)).ToList();
            var passives = heldItems.Where(h => idx.IsPassive(h.Id)).Select(h => Vm.Held(idx, h)).ToList();
            Weapons.ItemsSource = weapons;
            Passives.ItemsSource = passives;
            NoWeapons.Visibility = weapons.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            NoPassives.Visibility = passives.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ShowStatus(string title, string text)
        {
            StatusTitle.Text = title;
            StatusText.Text = text;
            StatusPanel.Visibility = Visibility.Visible;
            RunPanel.Visibility = Visibility.Collapsed;
        }
    }
}
