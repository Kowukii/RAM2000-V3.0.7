using System;
using System.Windows.Input;

namespace RAM100_PRISM_2.Base
{
    /// <summary>
    /// 一个简单的命令实现，用于MVVM模式中的UI命令绑定
    /// </summary>
    public class RelayCommand : ICommand
    {
        private readonly Action<object> _execute;
        private readonly Predicate<object> _canExecute;

        /// <summary>
        /// 初始化RelayCommand的新实例
        /// </summary>
        /// <param name="execute">命令执行时要执行的操作</param>
        /// <param name="canExecute">确定命令是否可以执行的谓词</param>
        public RelayCommand(Action<object> execute, Predicate<object> canExecute = null)
        {
            _execute = execute ?? throw new ArgumentNullException(nameof(execute));
            _canExecute = canExecute;
        }

        /// <summary>
        /// 确定命令是否可以在其当前状态下执行
        /// </summary>
        /// <param name="parameter">命令使用的参数</param>
        /// <returns>如果可以执行此命令，则为true；否则为false</returns>
        public bool CanExecute(object parameter) => _canExecute?.Invoke(parameter) ?? true;

        /// <summary>
        /// 执行命令
        /// </summary>
        /// <param name="parameter">命令使用的参数</param>
        public void Execute(object parameter) => _execute(parameter);

        /// <summary>
        /// 当发生影响命令是否应执行的操作时发生
        /// </summary>
        public event EventHandler CanExecuteChanged
        {
            add => CommandManager.RequerySuggested += value;
            remove => CommandManager.RequerySuggested -= value;
        }
    }
}
