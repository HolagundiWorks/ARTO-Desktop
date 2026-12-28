using Esti.Infrastructure;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Arto.Launcher;

/// <summary>The admin panel: who may sign in to the company, kept in the company folder and nowhere else.</summary>
internal sealed partial class MainWindow
{
    private static readonly string[] Roles = ["Viewer", "Estimator", "Manager", "Administrator"];

    private bool Administrator => user is null ? !data.Accounts.Required : user.Administrator;

    private void ShowUsers() => Try(() =>
    {
        if (data is null) return;
        var accounts = data.Accounts;
        var users = accounts.Users();
        list.SelectedItem = null;
        managingUsers = true;
        detail.Children.Clear();
        detail.Children.Add(Text("Users", heading: true));
        detail.Children.Add(Command("Back to projects", () => Reload(null)));

        if (users.Count == 0)
        {
            detail.Children.Add(Text("This company has no users, so it opens without signing in. Add an administrator to turn sign-in on."));
            AddUserForm(accounts, first: true);
            return;
        }

        if (user is { } me)
        {
            Section("My password");
            var changed = Password("New password");
            var again = Password("New password again");
            Act("Change my password", async () =>
            {
                var password = Matching(changed, again);
                await Task.Run(() => accounts.SetPassword(me.Name, password));
                return "Your password is changed.";
            });
        }
        if (!Administrator) return;

        Section("Accounts");
        var names = new ListView
        {
            ItemsSource = users.Select(item => $"{item.Name} · {item.Role}").ToList(), MaxHeight = 220, Width = 420,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        detail.Children.Add(names);
        var chosen = new StackPanel { Spacing = 8 };
        detail.Children.Add(chosen);
        names.SelectionChanged += (_, _) =>
        {
            chosen.Children.Clear();
            if (names.SelectedIndex < 0) return;
            var picked = users[names.SelectedIndex];
            var role = new ComboBox { Header = $"Role of {picked.Name}", ItemsSource = Roles, SelectedIndex = (int)picked.Role, Width = 320 };
            chosen.Children.Add(role);
            Act("Change role", () =>
            {
                accounts.SetRole(picked.Name, (UserRole)role.SelectedIndex);
                return Task.FromResult($"{picked.Name} is now {Roles[role.SelectedIndex]}.");
            }, chosen);
            var changed = Password("New password", chosen);
            var again = Password("New password again", chosen);
            Act("Set password", async () =>
            {
                var password = Matching(changed, again);
                await Task.Run(() => accounts.SetPassword(picked.Name, password));
                return $"The password of {picked.Name} is changed.";
            }, chosen);
            Act("Remove user", async () =>
            {
                if (!await Confirm("Remove user", $"{picked.Name} will no longer be able to sign in.", "Remove")) return "";
                accounts.Remove(picked.Name);
                return $"{picked.Name} is removed.";
            }, chosen);
        };

        AddUserForm(accounts, first: false);
        Section("Sign-in");
        Act("Turn sign-in off", async () =>
        {
            if (!await Confirm("Turn sign-in off",
                "This removes every user. Anyone who can open the company folder can then use it.", "Turn off")) return "";
            accounts.TurnOff();
            user = null;
            return "Sign-in is off.";
        });
    });

    private void AddUserForm(CompanyAccounts accounts, bool first)
    {
        Section(first ? "Administrator" : "Add a user");
        var name = new TextBox { Header = "User name", Width = 320, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = 80 };
        detail.Children.Add(name);
        var password = Password($"Password ({CompanyAccounts.MinimumPassword} characters or more)");
        var again = Password("Password again");
        var role = new ComboBox { Header = "Role", ItemsSource = Roles, SelectedIndex = first ? 3 : 1, IsEnabled = !first, Width = 320 };
        detail.Children.Add(role);
        if (!first)
            detail.Children.Add(Text("Viewer: opens projects. Estimator and Manager: also create and edit them. Administrator: also manages users.", caption: true));
        Act(first ? "Add administrator" : "Add user", async () =>
        {
            var (typed, secret, level) = (name.Text, Matching(password, again), (UserRole)role.SelectedIndex);
            await Task.Run(() => accounts.Add(typed, secret, level));
            // Whoever turns sign-in on is its first administrator, and stays signed in.
            if (first) user = accounts.Users()[0];
            return $"{typed.Trim()} can now sign in.";
        });
    }

    private void Section(string title)
    {
        var heading = Text(title);
        heading.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        heading.Margin = new(0, 16, 0, 0);
        detail.Children.Add(heading);
    }

    private PasswordBox Password(string header, Panel? panel = null)
    {
        var box = new PasswordBox { Header = header, Width = 320, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = 200 };
        (panel ?? detail).Children.Add(box);
        return box;
    }

    private static string Matching(PasswordBox first, PasswordBox second) => first.Password == second.Password
        ? first.Password : throw new ArgumentException("The two passwords are not the same.");

    private void Act(string text, Func<Task<string>> act, Panel? panel = null)
    {
        var button = new Button { Content = text, MinHeight = 28 };
        button.Click += async (_, _) =>
        {
            button.IsEnabled = false;
            try
            {
                if (await act() is { Length: > 0 } said)
                {
                    ShowUsers();
                    status.Text = said;
                }
            }
            catch (Exception error) when (Company.Expected(error)) { status.Text = error.Message; }
            finally { button.IsEnabled = true; }
        };
        (panel ?? detail).Children.Add(button);
    }

    private async Task<bool> Confirm(string title, string message, string yes) => await Show(new ContentDialog
    {
        Title = title, Content = Text(message), PrimaryButtonText = yes, CloseButtonText = "Cancel"
    }) == ContentDialogResult.Primary;
}
