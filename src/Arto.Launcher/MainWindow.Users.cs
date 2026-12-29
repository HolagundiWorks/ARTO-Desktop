using Esti.Infrastructure;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Arto.Launcher;

/// <summary>The admin panel: who may sign in to the company. Accounts are kept in the company folder and nowhere else.</summary>
internal sealed partial class MainWindow
{
    private static readonly string[] Roles = ["Viewer", "Estimator", "Manager", "Administrator"];

    private async Task ShowUsers()
    {
        if (desk is null) return;
        try
        {
            var users = (await desk.Read()).Users;
            Page("Users");

            if (users.Length == 0)
            {
                detail.Children.Add(Text("This company has no users, so it opens without signing in. Add an administrator to turn sign-in on."));
                AddUserForm(first: true);
                return;
            }

            if (desk.User is { Length: > 0 } me)
            {
                Section("My password");
                var changed = Password("New password");
                var again = Password("New password again");
                Act("Change my password", async () =>
                {
                    await desk.ChangeUser(new(DeskUserChange.SetPassword, me, Matching(changed, again)));
                    return "Your password is changed.";
                });
            }
            if (desk.Role != UserRole.Administrator) return;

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
                Act("Change role", async () =>
                {
                    await desk.ChangeUser(new(DeskUserChange.SetRole, picked.Name, Role: (UserRole)role.SelectedIndex));
                    return $"{picked.Name} is now {Roles[role.SelectedIndex]}.";
                }, chosen);
                var changed = Password("New password", chosen);
                var again = Password("New password again", chosen);
                Act("Set password", async () =>
                {
                    await desk.ChangeUser(new(DeskUserChange.SetPassword, picked.Name, Matching(changed, again)));
                    return $"The password of {picked.Name} is changed.";
                }, chosen);
                Act("Remove user", async () =>
                {
                    if (!await Confirm("Remove user", $"{picked.Name} will no longer be able to sign in.", "Remove")) return "";
                    await desk.ChangeUser(new(DeskUserChange.Remove, picked.Name));
                    return $"{picked.Name} is removed.";
                }, chosen);
            };

            AddUserForm(first: false);
            // Turning sign-in off is done at the company itself, and ends serving it.
            if (desk is not LocalDesk local) return;
            Section("Sign-in");
            Act("Turn sign-in off", async () =>
            {
                if (!await Confirm("Turn sign-in off",
                    "This removes every user. Anyone who can open the company folder can then use it, and other PCs can no longer connect.",
                    "Turn off")) return "";
                StopServing();
                local.Accounts.TurnOff();
                local.SignedIn(null);
                return "Sign-in is off.";
            });
        }
        catch (Exception error) when (CompanyDesk.Expected(error)) { status.Text = error.Message; }
    }

    private void AddUserForm(bool first)
    {
        Section(first ? "Administrator" : "Add a user");
        var name = Box("User name");
        var password = Password($"Password ({CompanyAccounts.MinimumPassword} characters or more)");
        var again = Password("Password again");
        var role = new ComboBox { Header = "Role", ItemsSource = Roles, SelectedIndex = first ? 3 : 1, IsEnabled = !first, Width = 320 };
        detail.Children.Add(role);
        if (!first)
            detail.Children.Add(Text("Viewer: opens projects. Estimator and Manager: also create and edit them. Administrator: also manages users.", caption: true));
        Act(first ? "Add administrator" : "Add user", async () =>
        {
            var typed = name.Text.Trim();
            await desk!.ChangeUser(new(DeskUserChange.Add, typed, Matching(password, again), (UserRole)role.SelectedIndex));
            return $"{typed} can now sign in.";
        });
    }

    /// <summary>Takes the right-hand side for a page of its own, with the way back to the projects.</summary>
    private void Page(string title)
    {
        list.SelectedItem = null;
        onPage = true;
        SetFull(true);
        detail.Children.Clear();
        detail.Children.Add(Text(title, heading: true));
        detail.Children.Add(Command("Back to projects", () => _ = Reload(null)));
    }

    private void Section(string title)
    {
        var heading = Text(title);
        heading.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        heading.Margin = new(0, 16, 0, 0);
        detail.Children.Add(heading);
    }

    private TextBox Box(string header, string value = "")
    {
        var box = new TextBox
        {
            Header = header, Text = value, Width = 320, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = 200,
            IsSpellCheckEnabled = false
        };
        detail.Children.Add(box);
        return box;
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
                    await ShowUsers();
                    status.Text = said;
                }
            }
            catch (Exception error) when (CompanyDesk.Expected(error)) { status.Text = error.Message; }
            finally { button.IsEnabled = true; }
        };
        (panel ?? detail).Children.Add(button);
    }

    private async Task<bool> Confirm(string title, string message, string yes) => await Show(new ContentDialog
    {
        Title = title, Content = Text(message), PrimaryButtonText = yes, CloseButtonText = "Cancel"
    }) == ContentDialogResult.Primary;
}
