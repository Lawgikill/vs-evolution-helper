using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VSEvolutionHelper.Core;
using VSEvolutionHelper.UI;

namespace VSEvolutionHelper.Views
{
    /// <summary>The priority picks: the default list and the stage profiles that replace it on their stage.</summary>
    public partial class PrioritiesView : UserControl
    {
        private AppController _app;
        private string _run = "";
        /// <summary>One section per stage profile, kept while the profile exists (so a search box keeps its focus).</summary>
        private readonly Dictionary<string, ProfileSection> _sections = new Dictionary<string, ProfileSection>();

        private sealed class ProfileSection
        {
            public StackPanel Panel;
            public TextBlock Title;
            public Border InUse;
            public PriorityEditor Editor;
        }

        public PrioritiesView()
        {
            InitializeComponent();
        }

        internal void Attach(AppController app)
        {
            _app = app;
            DefaultPicks.Attach(app);
            app.Session.Changed += change =>
            {
                // Live states come often: only a run starting or ending (or another stage) matters here.
                var run = _app.Session.InRun ? "run:" + _app.Session.State.StageId : "";
                bool runChanged = run != _run;
                _run = run;
                if (runChanged || (change & (SessionChange.Catalog | SessionChange.Unlocks | SessionChange.Connection)) != 0) Render();
            };
            PriorityStore.Changed += Render;
            Render();
        }

        private void Render()
        {
            var session = _app.Session;
            var active = PriorityStore.ActiveProfile;
            bool inRun = session.InRun;

            DefaultPicks.Render();
            DefaultInUse.Visibility = inRun && active == null ? Visibility.Visible : Visibility.Collapsed;

            // Sections: drop the deleted profiles, add new ones, and keep them in stage-name order.
            var profiles = PriorityStore.Profiles;
            foreach (var gone in _sections.Keys.Where(k => !profiles.Contains(k)).ToList())
            {
                ProfilePanels.Children.Remove(_sections[gone].Panel);
                _sections.Remove(gone);
            }
            foreach (var id in profiles)
                if (!_sections.ContainsKey(id)) _sections[id] = NewSection(id);
            var ordered = _sections.OrderBy(kv => StageProfiles.Name(session, kv.Key), StringComparer.CurrentCultureIgnoreCase).ToList();
            for (int i = 0; i < ordered.Count; i++)
            {
                var section = ordered[i].Value;
                int at = ProfilePanels.Children.IndexOf(section.Panel);
                if (at != i)
                {
                    if (at >= 0) ProfilePanels.Children.RemoveAt(at);
                    ProfilePanels.Children.Insert(i, section.Panel);
                }
                section.Title.Text = StageProfiles.Name(session, ordered[i].Key).ToUpperInvariant();
                section.InUse.Visibility = inRun && active == ordered[i].Key ? Visibility.Visible : Visibility.Collapsed;
                section.Editor.Render();
            }

            // The stages that can still get one.
            var choices = StageProfiles.Choices(session);
            var selected = (StageChoice.SelectedItem as KeyValuePair<string, string>?)?.Key;
            var shown = StageChoice.ItemsSource as List<KeyValuePair<string, string>>;
            if (shown == null || !shown.SequenceEqual(choices)) StageChoice.ItemsSource = choices; // (resetting it would close an open list)
            else choices = shown;
            // Suggest the stage being played if it has none yet.
            var pick = choices.FindIndex(c => c.Key == selected);
            if (pick < 0 && inRun) pick = choices.FindIndex(c => c.Key == session.State.StageId);
            StageChoice.SelectedIndex = pick;
            StageChoice.IsEnabled = choices.Count > 0;
            NoStages.Visibility = choices.Count == 0 && (session.Unlocks?.Stages == null || session.Unlocks.Stages.Count == 0) ? Visibility.Visible : Visibility.Collapsed;
            AddProfile.IsEnabled = StageChoice.SelectedIndex >= 0;
        }

        private ProfileSection NewSection(string stageId)
        {
            var s = new ProfileSection { Panel = new StackPanel() };
            var header = new DockPanel { Margin = new Thickness(0, 22, 0, 2) };
            var remove = new Button { Content = "Remove profile", Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(8, 2, 8, 2), VerticalAlignment = VerticalAlignment.Center };
            remove.Click += (o, e) => Remove(stageId);
            DockPanel.SetDock(remove, Dock.Right);
            header.Children.Add(remove);
            s.InUse = new Border
            {
                Background = (Brush)FindResource("Gold"), CornerRadius = new CornerRadius(3), Padding = new Thickness(6, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed, ToolTip = "The picks of the run you're playing",
                Child = new TextBlock { Text = "IN USE NOW", Foreground = (Brush)FindResource("Dark"), FontWeight = FontWeights.Bold, FontSize = 10 },
            };
            DockPanel.SetDock(s.InUse, Dock.Right);
            header.Children.Add(s.InUse);
            s.Title = new TextBlock { Style = (Style)FindResource("SectionHeader"), Margin = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
            header.Children.Add(s.Title);
            s.Panel.Children.Add(header);
            s.Panel.Children.Add(new TextBlock
            {
                Text = "On this stage instead of your default picks.", Foreground = (Brush)FindResource("Muted"), FontSize = 11,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6),
            });
            s.Editor = new PriorityEditor { Profile = stageId };
            s.Editor.Attach(_app);
            s.Panel.Children.Add(s.Editor);
            return s;
        }

        private void Remove(string stageId)
        {
            var name = StageProfiles.Name(_app.Session, stageId);
            var answer = MessageBox.Show(Window.GetWindow(this), $"Remove your {name} profile? On {name} your default picks are used again.",
                "Remove stage profile", MessageBoxButton.OKCancel, MessageBoxImage.Question);
            if (answer == MessageBoxResult.OK) PriorityStore.DeleteProfile(stageId);
        }

        private void StageChoice_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
            AddProfile.IsEnabled = StageChoice.SelectedIndex >= 0;

        private void AddProfile_Click(object sender, RoutedEventArgs e)
        {
            if (StageChoice.SelectedItem is KeyValuePair<string, string> stage) PriorityStore.CreateProfile(stage.Key);
        }
    }
}
