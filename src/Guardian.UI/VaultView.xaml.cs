using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Guardian.Windows;
using Microsoft.Win32;

namespace Guardian.UI;

public partial class VaultView : UserControl
{
    private bool opened;
    public VaultView() => InitializeComponent();
    private VaultViewModel Model => (VaultViewModel)DataContext;

    public void Enter()
    {
        if (!opened && IsLoaded && IsVisible)
        {
            opened = true;
            Dispatcher.BeginInvoke(async () =>
            {
                if (IsVisible) await Model.RefreshAsync();
                else opened = false;
            }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        }
    }

    public void ClearSecrets()
    {
        NewPassword?.Clear();
        RepeatPassword?.Clear();
        if (Application.Current?.Windows is { } windows)
            foreach (var dialog in windows.OfType<Window>().Where(w => w.Tag as string == "GuardianVaultSecret").ToArray())
                dialog.Close();
    }

    private void ViewLoaded(object sender, RoutedEventArgs e) => Enter();
    private void Touch(object sender, RoutedEventArgs e) => Model.Touch();
    private void ViewUnloaded(object sender, RoutedEventArgs e) => ClearSecrets();
    private void TabChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ReferenceEquals(sender, e.Source)) ClearSecrets();
    }

    private void Lock(object sender, RoutedEventArgs e)
    {
        ClearSecrets();
        Model.RequestLock();
    }

    private void Cancel(object sender, RoutedEventArgs e) => Model.Cancel();
    private async void ReviewInterruptedExports(object sender, RoutedEventArgs e) => await Model.RefreshInterruptedExportsAsync();

    private async void Refresh(object sender, RoutedEventArgs e) => await Model.RefreshAsync();
    private async void Unlock(object sender, RoutedEventArgs e) => await UnlockCoreAsync(false);
    private async void Recover(object sender, RoutedEventArgs e) => await UnlockCoreAsync(true);

    private async Task UnlockCoreAsync(bool recovery)
    {
        if (Model.Busy) return;
        byte[]? value = SecretDialog(recovery ? "Clave de recuperación" : "Contraseña de la bóveda", repeat: false);
        if (value is null) return;
        try { await Model.UnlockAsync(value, recovery); }
        finally { VaultStore.Erase(value); }
    }

    private async void Create(object sender, RoutedEventArgs e)
    {
        if (Model.Busy) return;
        byte[] secret = ReadSecret(NewPassword);
        byte[] repeated = ReadSecret(RepeatPassword);
        byte[]? recovery = null;
        try
        {
            if (!CryptographicOperations.FixedTimeEquals(secret, repeated))
            {
                Model.Status = "Las dos contraseñas deben coincidir.";
                return;
            }
            if (RecoveryOption.IsChecked is true) recovery = VaultStore.NewRecoveryCode();
            ClearSecrets();
            byte[]? saved = await Model.CreateAsync(VaultName.Text, secret, recovery);
            if (saved is not null)
            {
                try { ShowRecovery(saved); }
                finally { VaultStore.Erase(saved); }
            }
        }
        finally
        {
            VaultStore.Erase(secret);
            VaultStore.Erase(repeated);
            VaultStore.Erase(recovery);
        }
    }

    private void StrengthChanged(object sender, RoutedEventArgs e)
    {
        if (Strength is null) return;
        using var password = NewPassword.SecurePassword;
        Strength.Text = password.Length switch
        {
            < 12 => "Usa al menos 12 caracteres.",
            < 18 => "Longitud aceptada. Una frase más larga resiste mejor las pruebas de contraseñas.",
            _ => "Longitud favorable. Utiliza una frase única y difícil de adivinar."
        };
    }

    private async void ChangePassword(object sender, RoutedEventArgs e)
    {
        if (Model.Busy || !Model.Unlocked) return;
        var value = SecretDialog("Contraseña nueva y confirmación", repeat: true);
        if (value is null) return;
        try { await Model.ChangePasswordAsync(value); }
        finally { VaultStore.Erase(value); }
    }

    private void PickFiles(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog { Multiselect = true, Title = "Selecciona archivos propios para copiar" };
        if (Model.Unlocked && !Model.Busy && picker.ShowDialog(Window.GetWindow(this)) == true)
            Model.SelectImports(picker.FileNames);
    }

    private void PickFolder(object sender, RoutedEventArgs e)
    {
        if (Model.Unlocked && !Model.Busy && ChooseFolder("Selecciona una carpeta propia para copiar") is { } path)
            Model.SelectImports([path]);
    }

    private void SelectPath(object sender, RoutedEventArgs e)
    {
        string path = Model.FolderPath.Trim().Trim('"');
        if (Path.IsPathFullyQualified(path)) Model.SelectImports([path]);
        else Model.Status = "Escribe una ruta local completa.";
    }

    private void DragFiles(object sender, DragEventArgs e) => ReceiveFiles(e, drop: false);

    private void DropFiles(object sender, DragEventArgs e) => ReceiveFiles(e, drop: true);

    private void ReceiveFiles(DragEventArgs e, bool drop)
    {
        e.Handled = true;
        e.Effects = DragDropEffects.None;
        if (!Model.Unlocked || Model.Busy || !e.AllowedEffects.HasFlag(DragDropEffects.Copy)) return;
        try
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop, autoConvert: false)) return;
            if (drop)
            {
                if (e.Data.GetData(DataFormats.FileDrop, autoConvert: false) is not string[] { Length: > 0 } paths) return;
                Model.SelectImports(paths);
            }
            e.Effects = DragDropEffects.Copy;
        }
        catch (COMException)
        {
            // The shell may withdraw its OLE object before the target receives the drop.
            if (drop) Model.Status = "El origen dejó de ofrecer los archivos. Puedes usar Elegir archivos o Elegir carpeta.";
        }
    }

    private async void Import(object sender, RoutedEventArgs e) => await Model.ImportAsync();

    private async void Export(object sender, RoutedEventArgs e)
    {
        if (Model.Busy || Model.SelectedFile is null) return;
        var decision = MessageBox.Show(Window.GetWindow(this),
            "La exportación crea una copia descifrada. Elige una carpeta propia donde puedas proteger el acceso.",
            "Confirmar exportación descifrada", MessageBoxButton.OKCancel, MessageBoxImage.Information, MessageBoxResult.Cancel);
        if (decision != MessageBoxResult.OK) return;
        string input = Model.ExportFolder.Trim();
        string? path = input.Length == 0 ? ChooseFolder("Destino de la copia descifrada") : input;
        if (path is not null) await Model.ExportAsync(path);
    }

    private async void Backup(object sender, RoutedEventArgs e)
    {
        if (Model.Busy || !Model.Unlocked || ChooseFolder("Destino del respaldo cifrado") is not { } path) return;
        var secret = SecretDialog("Verificar la contraseña del respaldo", repeat: false);
        if (secret is null) return;
        try { await Model.BackupAsync(path, secret); }
        finally { VaultStore.Erase(secret); }
    }

    private async void Restore(object sender, RoutedEventArgs e)
    {
        if (Model.Busy || ChooseFolder("Selecciona la carpeta del respaldo .guardianvault") is not { } path) return;
        bool recovery = MessageBox.Show(Window.GetWindow(this), "¿Quieres usar la clave de recuperación del respaldo?",
            "Restaurar respaldo cifrado", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
        var secret = SecretDialog(recovery ? "Clave de recuperación del respaldo" : "Contraseña del respaldo", repeat: false);
        if (secret is null) return;
        try { await Model.RestoreAsync(path, secret, recovery); }
        finally { VaultStore.Erase(secret); }
    }

    private string? ChooseFolder(string title)
    {
        var picker = new OpenFolderDialog { Title = title };
        return picker.ShowDialog(Window.GetWindow(this)) == true ? picker.FolderName : null;
    }

    private byte[]? SecretDialog(string title, bool repeat)
    {
        var container = new StackPanel { Margin = new Thickness(16) };
        var dialog = LocalDialog(title, container);
        var field = MakePassword("VaultSecret", title);
        container.Children.Add(field);
        var confirmation = MakePassword("VaultSecretRepeat", "Repetir contraseña");
        if (repeat) container.Children.Add(confirmation);
        var confirm = new Button { Content = "Continuar", IsDefault = true, Margin = new Thickness(0, 8, 0, 0) };
        container.Children.Add(confirm);
        byte[]? result = null;
        confirm.Click += (_, _) =>
        {
            byte[] value = ReadSecret(field);
            byte[] other = ReadSecret(confirmation);
            try
            {
                if (repeat && !CryptographicOperations.FixedTimeEquals(value, other)) return;
                result = value.ToArray();
                dialog.DialogResult = true;
            }
            finally
            {
                VaultStore.Erase(value);
                VaultStore.Erase(other);
            }
        };
        dialog.Loaded += (_, _) => field.Focus();
        try
        {
            dialog.ShowDialog();
            return result;
        }
        finally { field.Clear(); confirmation.Clear(); }
    }

    private static PasswordBox MakePassword(string id, string label)
    {
        var box = new PasswordBox { MaxLength = 256, Padding = new Thickness(7), Margin = new Thickness(0, 0, 0, 6) };
        System.Windows.Automation.AutomationProperties.SetAutomationId(box, id);
        System.Windows.Automation.AutomationProperties.SetName(box, label);
        return box;
    }

    private void ShowRecovery(byte[] recovery)
    {
        var container = new StackPanel { Margin = new Thickness(16) };
        var dialog = LocalDialog("Guarda tu clave de recuperación", container);
        container.Children.Add(new TextBlock { Text = "Guárdala en un lugar seguro separado de la bóveda. Se muestra una sola vez.",
            TextWrapping = TextWrapping.Wrap });
        var display = new TextBox { Text = Encoding.ASCII.GetString(recovery), IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 9, 0, 9) };
        container.Children.Add(display);
        var confirm = new Button { Content = "Cerrar", IsCancel = true };
        container.Children.Add(confirm);
        try { dialog.ShowDialog(); }
        finally { display.Clear(); }
    }

    private Window LocalDialog(string title, StackPanel content)
    {
        var dialog = new Window { Owner = Window.GetWindow(this), Title = title, Content = content,
            Tag = "GuardianVaultSecret", Width = 430, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        dialog.SetResourceReference(ForegroundProperty, "TextBrush");
        dialog.SetResourceReference(BackgroundProperty, "PanelBrush");
        return dialog;
    }

    private static unsafe byte[] ReadSecret(PasswordBox box)
    {
        using var secret = box.SecurePassword;
        nint buffer = Marshal.SecureStringToGlobalAllocUnicode(secret);
        try
        {
            var input = new ReadOnlySpan<char>((void*)buffer, secret.Length);
            byte[] result = new byte[Encoding.UTF8.GetByteCount(input)];
            Encoding.UTF8.GetBytes(input, result);
            return result;
        }
        finally { Marshal.ZeroFreeGlobalAllocUnicode(buffer); }
    }
}
