using Esti.Domain;
using Esti.Infrastructure;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Esti.WinUI;

/// <summary>
/// ARTO chooses a project's client, contractor and third parties from the company's lists. The lists themselves are made
/// and changed in ARTO Office, so nothing about a party is typed here.
/// </summary>
public sealed partial class ProjectWindow
{
    /// <summary>Reads the lists again once this window is used after ARTO Office. Each page sets its own.</summary>
    private Action? partiesChanged;

    private void ReadPartiesAgain(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated || partiesChanged is not { } read) return;
        try { read(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            App.Log.Error("company lists", error);
            ReportStatus(error.Message, Alert.Error);
        }
    }

    private Button OfficeButton(string text = "Open ARTO Office") => Action(text, () => { OpenOffice(); return Task.CompletedTask; });

    /// <summary>Where the lists are changed, said once under the choices.</summary>
    private UIElement WherePartiesAre() => IsClient
        ? Label("Clients and third parties are added in ARTO Office on the server PC.")
        : new StackPanel { Spacing = WorkspaceSpacing.Related, Children = { Label("Clients and third parties are added and changed in ARTO Office."), Actions(OfficeButton()) } };

    /// <summary>A name from one of the company's lists. A name an older project has that is not listed stays as a choice.</summary>
    private sealed class PartyChoice
    {
        private readonly string held;
        private string[] listed = [];
        public ComboBox Box { get; }
        public string Name => Box.SelectedItem as string ?? "";

        public PartyChoice(Panel page, string title, string value)
        {
            held = value;
            Box = AddChoice(page, title, value, []);
            AutomationProperties.SetName(Box, title);
        }

        public void List(IEnumerable<string> names)
        {
            string[] now = [.. names.Append(held).Prepend("").Distinct()];
            if (now.SequenceEqual(listed)) return;
            var chosen = Name;
            Box.ItemsSource = listed = now;
            Box.SelectedItem = now.Contains(chosen) ? chosen : "";
        }
    }

    /// <summary>The others on a project: each with its type and a way to take it off, and the list to add from.</summary>
    private sealed class ThirdPartyChoice
    {
        private sealed record Choice(ProjectThirdParty Party, string Label);

        private readonly IReadOnlyList<ProjectThirdParty>? held;
        private readonly List<ProjectThirdParty> chosen;
        private readonly ProjectWindow window;
        private readonly StackPanel rows = new() { Spacing = WorkspaceSpacing.Micro };
        private readonly ComboBox add = new() { Header = "Add a third party", DisplayMemberPath = nameof(Choice.Label), HorizontalAlignment = HorizontalAlignment.Stretch };
        private Choice[] listed = [];

        public ThirdPartyChoice(ProjectWindow window, Panel page, IReadOnlyList<ProjectThirdParty>? parties)
        {
            this.window = window;
            held = parties;
            chosen = [.. parties ?? []];
            page.Children.Add(rows);
            page.Children.Add(FormColumn(add));
            add.SelectionChanged += (_, _) =>
            {
                if (add.SelectedItem is not Choice choice) return;
                chosen.Add(choice.Party);
                // After the list has closed: it can't be filled again while it reports a choice.
                window.DispatcherQueue.TryEnqueue(Show);
            };
            Show();
        }

        /// <summary>The same list while nothing was changed, so that the form knows it has nothing to save.</summary>
        public IReadOnlyList<ProjectThirdParty>? Value => chosen.SequenceEqual(held ?? []) ? held : chosen.ToArray();

        public void List(OfficeProfile profile)
        {
            listed = [.. profile.ProjectParties().Select(item => new Choice(
                new(item.Type, item.Contact.Name, window.office.Snapshot(item.Contact)), $"{item.Contact.Name} · {item.Type}"))];
            Show();
        }

        private static bool Same(ProjectThirdParty one, ProjectThirdParty other) => one.Name.Equals(other.Name, StringComparison.OrdinalIgnoreCase) && one.Type == other.Type;

        private void Show()
        {
            rows.Children.Clear();
            foreach (var party in chosen)
            {
                var row = new Grid { ColumnSpacing = WorkspaceSpacing.Related };
                row.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
                row.Children.Add(window.SummaryRow(party.Type.Length > 0 ? party.Type : "Third party", party.Name));
                var remove = window.Action("Remove", () => { chosen.Remove(party); Show(); return Task.CompletedTask; });
                AutomationProperties.SetName(remove, $"Remove {party.Name}");
                Grid.SetColumn(remove, 1);
                row.Children.Add(remove);
                rows.Children.Add(row);
            }
            Choice[] left = [.. listed.Where(item => !chosen.Any(party => Same(party, item.Party)))];
            add.ItemsSource = left;
            add.SelectedIndex = -1;
            add.IsEnabled = left.Length > 0;
            add.PlaceholderText = left.Length > 0 ? "Choose" : listed.Length > 0 ? "All are on this project" : "None listed yet";
        }
    }

    /// <summary>A contractor's rate lists: who they are is in ARTO Office, what they charge is a rate and stays with the rates.</summary>
    private void ShowContractorRates(OfficeContact? selected = null)
    {
        var page = Show("contractor-rates", "Contractor rates");
        void Again() => ShowContractorRates(selected);
        var contractors = office.Read().Contractors;
        if (contractors.Length == 0)
        {
            page.Children.Add(EmptyState("user", "No contractors yet."));
            page.Children.Add(WherePartiesAre());
            partiesChanged = () => { if (office.Read().Contractors.Length > 0) Again(); };
            return;
        }
        selected = contractors.FirstOrDefault(item => item.Id == selected?.Id) ?? contractors[0];
        var picker = new ComboBox { Header = "Contractor", ItemsSource = contractors, DisplayMemberPath = nameof(OfficeContact.DisplayLabel),
            SelectedItem = selected, HorizontalAlignment = HorizontalAlignment.Stretch };
        page.Children.Add(FormColumn(picker));
        var list = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch, IsTabStop = false };
        page.Children.Add(list);
        void Refresh()
        {
            if (picker.SelectedItem is not OfficeContact contact) return;
            selected = contact;
            list.Content = ContractorRateSection(contact);
        }
        picker.SelectionChanged += (_, _) => Refresh();
        Refresh();
        partiesChanged = () => { if (!office.Read().Contractors.SequenceEqual(contractors)) Again(); };
    }
}
