using System.Windows.Controls;
using Guardian.Core;
using Guardian.UI;

namespace Guardian.Windows.Tests;

public sealed class SetupWindowTests
{
    [Fact]
    public async Task SetupCanLoadItsCompiledViewsAndThemesOnAnStaThread()
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                var app = new App();
                app.InitializeComponent();
                var highContrast = new System.Windows.ResourceDictionary
                {
                    Source = new Uri("/GuardianPCPro;component/Themes/HighContrast.xaml", UriKind.Relative)
                };
                Assert.True(highContrast.Contains("TextBrush"));
                var window = new SetupWindow(new GuardianSettings(ReduceMotion: true), []);
                Assert.Equal("Tu equipo, tus datos", Assert.IsType<TextBlock>(window.FindName("StepTitle")).Text);
                Assert.Null(window.Choices);
                window.Close();
                app.Shutdown();
                completion.SetResult();
            }
            catch (Exception error)
            {
                completion.SetException(error);
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await completion.Task.WaitAsync(TimeSpan.FromSeconds(15));
    }
}
