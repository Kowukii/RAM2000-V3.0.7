using Prism.Events;

namespace RAM100_PRISM_2.Events
{
    /// <summary>
    /// 发布此事件表示需要对整个系统执行紧急停机（立即停止电机并禁止重启）
    /// 订阅者应尽快停止定时器并调用 Stop/Disconnect
    /// </summary>
    public class MotorEmergencyStopEvent : PubSubEvent { }
}
