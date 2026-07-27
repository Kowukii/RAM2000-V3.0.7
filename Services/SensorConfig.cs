using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RAM100_PRISM_2.Services
{
    public class SensorConfig
    {
        // 默认值设为 0.0204，防止读取失败时出错
        public double Ch1SensorFactor { get; set; } = 0.0204;
        public double Ch2SensorFactor { get; set; } = 0.0204;
        public double Ch3SensorFactor { get; set; } = 0.0204;
        public double Ch4SensorFactor { get; set; } = 0.0204;
    }
}
