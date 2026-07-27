using ScottPlot;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System.Xaml;
using System.Xaml.Permissions;
using RAM100_PRISM_2.ViewModels;
using HelixToolkit.Wpf;
using Microsoft.Win32;

namespace RAM100_PRISM_2.Views
{
    /// <summary>
    /// Index.xaml 的交互逻辑
    /// </summary>
    public partial class Index : UserControl
    {
        private HelixToolkit.Wpf.HelixViewport3D _helixViewport;
        private Model3DGroup _modelGroup;

        public Index()
        {
            InitializeComponent();
            //Initialize3DViewport();
        }

        //private void Initialize3DViewport()
        //{
        //    // 创建Helix 3D视口
        //    _helixViewport = new HelixToolkit.Wpf.HelixViewport3D
        //    {
        //        Background = new SolidColorBrush(Color.FromRgb(245, 245, 245)),
        //        ShowCoordinateSystem = true,
        //        ShowViewCube = true
        //    };

        //    // 设置ViewCube的文本
        //    _helixViewport.ViewCubeBackText = "后";
        //    _helixViewport.ViewCubeFrontText = "前";
        //    _helixViewport.ViewCubeLeftText = "左";
        //    _helixViewport.ViewCubeRightText = "右";
        //    _helixViewport.ViewCubeTopText = "上";
        //    _helixViewport.ViewCubeBottomText = "下";

        //    // 添加默认的光源
        //    var ambientLight = new ModelVisual3D
        //    {
        //        Content = new AmbientLight(Color.FromRgb(80, 80, 80))
        //    };
        //    _helixViewport.Children.Add(ambientLight);

        //    var directionalLight = new ModelVisual3D
        //    {
        //        Content = new DirectionalLight(Colors.White, new Vector3D(-1, -1, -1))
        //    };
        //    _helixViewport.Children.Add(directionalLight);

        //    // 创建模型组
        //    _modelGroup = new Model3DGroup();

        //    // 将视口添加到容器
        //    Viewport3DContainer.Children.Clear();
        //    Viewport3DContainer.Children.Add(_helixViewport);
        //}

        //private void OpenModelButton_Click(object sender, RoutedEventArgs e)
        //{
        //    // 创建打开文件对话框
        //    var openFileDialog = new OpenFileDialog
        //    {
        //        Title = "打开3D模型文件",
        //        Filter = "所有支持格式|*.stl;*.obj;*.stp;*.step|" +
        //                 "STL文件|*.stl|" +
        //                 "OBJ文件|*.obj|" +
        //                 "STEP文件|*.stp;*.step|" +
        //                 "所有文件|*.*",
        //        FilterIndex = 1
        //    };

        //    if (openFileDialog.ShowDialog() == true)
        //    {
        //        string filePath = openFileDialog.FileName;
        //        string extension = System.IO.Path.GetExtension(filePath).ToLower();

        //        try
        //        {
        //            Load3DModel(filePath, extension);
        //        }
        //        catch (Exception ex)
        //        {
        //            MessageBox.Show($"加载模型失败: {ex.Message}\n\n提示: STP格式建议先转换为STL格式后加载。",
        //                "错误",
        //                MessageBoxButton.OK,
        //                MessageBoxImage.Error);
        //        }
        //    }
        //}

        //private void Load3DModel(string filePath, string extension)
        //{
        //    Model3D model = null;
        //    string actualFilePath = filePath;

        //    try
        //    {
        //        switch (extension)
        //        {
        //            case ".stl":
        //                // 使用HelixToolkit.Wpf的STL加载功能
        //                var importer = new HelixToolkit.Wpf.StLReader();
        //                model = importer.Read(filePath);
        //                break;

        //            case ".obj":
        //                // OBJ格式
        //                var objReader = new HelixToolkit.Wpf.ObjReader();
        //                model = objReader.Read(filePath);
        //                break;

        //            case ".stp":
        //            case ".step":
        //                // STP/STEP格式 - 尝试自动转换
        //                bool useOnlineConverter = true; // 默认使用在线转换

        //                if (useOnlineConverter)
        //                {
        //                    // 使用在线转换服务
        //                    model = ConvertSTPUsingOnlineService(filePath);
        //                }
        //                else
        //                {
        //                    // 使用本地Python转换（如果系统中有FreeCAD或pythonocc）
        //                    string stlPath = ConvertSTPToSTL(filePath);
        //                    if (!string.IsNullOrEmpty(stlPath))
        //                    {
        //                        actualFilePath = stlPath;
        //                        var stlReader = new HelixToolkit.Wpf.StLReader();
        //                        model = stlReader.Read(stlPath);
        //                    }
        //                }

        //                if (model == null)
        //                {
        //                    // 自动转换失败，显示手动说明
        //                    var manualResult = ShowManualConversionDialog(filePath);
        //                    if (!string.IsNullOrEmpty(manualResult))
        //                    {
        //                        var stlReader = new HelixToolkit.Wpf.StLReader();
        //                        model = stlReader.Read(manualResult);
        //                    }
        //                    else
        //                    {
        //                        return;
        //                    }
        //                }
        //                break;

        //            case ".3ds":
        //                MessageBox.Show("3DS格式需要额外的库支持，建议转换为STL格式", "格式提示", MessageBoxButton.OK, MessageBoxImage.Information);
        //                return;

        //            case ".ply":
        //                MessageBox.Show("PLY格式需要额外的库支持，建议转换为STL格式", "格式提示", MessageBoxButton.OK, MessageBoxImage.Information);
        //                return;

        //            default:
        //                MessageBox.Show($"不支持的文件格式: {extension}\n目前支持: STL, OBJ, STP(需转换)", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        //                return;
        //        }
        //    }
        //    catch (Exception ex)
        //    {
        //        MessageBox.Show($"加载模型失败: {ex.Message}\n\n建议: 确保文件格式正确且未损坏", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        //        return;
        //    }

        //    if (model != null)
        //    {
        //        // 清空并添加新模型
        //        _helixViewport.Children.Clear();

        //        // 添加灯光
        //        var ambientLight = new ModelVisual3D
        //        {
        //            Content = new AmbientLight(Color.FromRgb(80, 80, 80))
        //        };
        //        _helixViewport.Children.Add(ambientLight);

        //        var directionalLight = new ModelVisual3D
        //        {
        //            Content = new DirectionalLight(Colors.White, new Vector3D(-1, -1, -1))
        //        };
        //        _helixViewport.Children.Add(directionalLight);

        //        // 添加模型到视口
        //        var modelVisual = new ModelVisual3D { Content = model };
        //        _helixViewport.Children.Add(modelVisual);

        //        // 自动缩放视图以适应模型
        //        _helixViewport.ZoomExtents();

        //        // 更新提示文字
        //        var textBlock = Viewport3DContainer.Children.OfType<TextBlock>().FirstOrDefault();
        //        if (textBlock != null)
        //        {
        //            textBlock.Visibility = Visibility.Collapsed;
        //        }
        //    }
        //}

        private string ConvertSTPToSTL(string stpPath)
        {
            try
            {
                // 创建输出STL文件路径
                string stlPath = System.IO.Path.ChangeExtension(stpPath, ".stl");

                // 检查Python脚本是否存在
                string pythonScriptPath = System.IO.Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory,
                    "stp_to_stl.py"
                );

                if (!System.IO.File.Exists(pythonScriptPath))
                {
                    return null;
                }

                // 执行Python转换脚本
                var psi = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "python",
                    Arguments = $"\"{pythonScriptPath}\" \"{stpPath}\" \"{stlPath}\"",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };

                using (var process = System.Diagnostics.Process.Start(psi))
                {
                    string output = process.StandardOutput.ReadToEnd();
                    string error = process.StandardError.ReadToEnd();
                    process.WaitForExit();

                    if (process.ExitCode == 0 && System.IO.File.Exists(stlPath))
                    {
                        return stlPath;
                    }
                }

                return null;
            }
            catch
            {
                return null;
            }
        }

        private Model3D ConvertSTPUsingOnlineService(string stpPath)
        {
            try
            {
                // 显示转换对话框，提供多个在线转换选项
                var dialogResult = ShowOnlineConversionDialog(stpPath);
                return null; // 需要用户手动选择转换后的文件
            }
            catch
            {
                return null;
            }
        }

        private string ShowManualConversionDialog(string stpPath)
        {
            // 创建一个对话框窗口
            var window = new Window
            {
                Title = "STP格式转换",
                Width = 600,
                Height = 500,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = Window.GetWindow(this),
                ResizeMode = ResizeMode.NoResize
            };

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var textBlock = new TextBlock
            {
                Text = "需要将STP文件转换为STL格式才能预览\n\n" +
                       "您可以选择以下方式：\n\n" +
                       "【方式1】在线转换（推荐）\n" +
                       "访问以下网站将STP转换为STL：\n" +
                       "• https://www.anyconv.com/stp-to-stl-converter/\n" +
                       "• https://convertio.co/zh/stp-stl/\n\n" +
                       "【方式2】使用CAD软件\n" +
                       "使用SolidWorks、FreeCAD等软件打开STP文件，\n" +
                       "然后导出为STL格式\n\n" +
                       "转换完成后，点击下方按钮加载STL文件",
                Margin = new Thickness(20),
                TextWrapping = TextWrapping.Wrap,
                FontSize = 14
            };

            var stackPanel = new StackPanel
            {
                //Orientation = Orientation.Horizontal,
                //HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(20)
            };

            string convertedFilePath = null;

            var openButton = new Button
            {
                Content = "打开转换后的STL文件",
                Width = 180,
                Height = 40,
                Margin = new Thickness(10),
                //HorizontalAlignment = HorizontalAlignment.Center
            };
            openButton.Click += (s, e) =>
            {
                var openFileDialog = new OpenFileDialog
                {
                    Title = "打开转换后的STL文件",
                    Filter = "STL文件|*.stl|所有文件|*.*",
                    FilterIndex = 1
                };

                if (openFileDialog.ShowDialog() == true)
                {
                    convertedFilePath = openFileDialog.FileName;
                    window.DialogResult = true;
                }
            };

            var cancelButton = new Button
            {
                Content = "取消",
                Width = 100,
                Height = 40,
                Margin = new Thickness(10),
                //HorizontalAlignment = HorizontalAlignment.Center
            };
            cancelButton.Click += (s, e) => window.Close();

            stackPanel.Children.Add(openButton);
            stackPanel.Children.Add(cancelButton);

            grid.Children.Add(textBlock);
            grid.Children.Add(stackPanel);
            Grid.SetRow(stackPanel, 1);

            window.Content = grid;

            if (window.ShowDialog() == true)
            {
                return convertedFilePath;
            }

            return null;
        }

        private bool ShowOnlineConversionDialog(string stpPath)
        {
            // 简化版本：直接跳转到手动转换对话框
            return false;
        }

        private void ResetViewButton_Click(object sender, RoutedEventArgs e)
        {
            if (_helixViewport != null)
            {
                // 重置相机位置
                _helixViewport.Camera.Position = new Point3D(500, 500, 500);
                _helixViewport.Camera.LookDirection = new Vector3D(-1, -1, -1);
                _helixViewport.Camera.UpDirection = new Vector3D(0, 0, 1);

                // 缩放到合适大小
                _helixViewport.ZoomExtents();
            }
        }

        private void FeedingAssistantButton_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            // 触发语言切换
            if (DataContext is IndexViewModel viewModel)
            {
                viewModel.SwitchLanguageCommand?.Execute();
            }
            e.Handled = true;
        }
    }
}
