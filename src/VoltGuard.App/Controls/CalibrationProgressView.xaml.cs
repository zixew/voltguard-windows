using System.Windows;
using System.Windows.Media;
using VoltGuard.Domain;
using Brush = System.Windows.Media.Brush;

namespace VoltGuard.App.Controls;

public partial class CalibrationProgressView : System.Windows.Controls.UserControl
{
    public static readonly DependencyProperty StageProperty =
        DependencyProperty.Register(nameof(Stage), typeof(CalibrationStage), typeof(CalibrationProgressView),
            new PropertyMetadata(CalibrationStage.Idle, (d, _) => ((CalibrationProgressView)d).UpdateSteps()));

    public CalibrationStage Stage
    {
        get => (CalibrationStage)GetValue(StageProperty);
        set => SetValue(StageProperty, value);
    }

    public CalibrationProgressView()
    {
        InitializeComponent();
        UpdateSteps();
    }

    private void UpdateSteps()
    {
        var steps = new[] { Step1, Step2, Step3, Step4, Step5 };
        var activeIdx = (int)Stage;
        var accent = TryFindResource("AccentBrush") as Brush;
        var hair = TryFindResource("BorderHairBrush") as Brush;

        for (var i = 0; i < steps.Length; i++)
        {
            var stepNum = i + 1;
            var isDoneOrActive = activeIdx >= stepNum && activeIdx <= 6;
            steps[i].BorderBrush = isDoneOrActive && accent is not null ? accent : hair;
            steps[i].BorderThickness = activeIdx == stepNum ? new Thickness(2) : new Thickness(1);
            steps[i].Opacity = activeIdx == 0 || activeIdx >= stepNum ? 1.0 : 0.5;
        }
    }
}
