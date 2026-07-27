using System;
using System.Linq;

namespace RAM100_PRISM_2.Utils
{
    public static class AutoControlLogic
    {
        // 强度增量区间阈值（g）
        private const double DIFF_THRESHOLD_HUGE = 50.0;
        private const double DIFF_THRESHOLD_LARGE = 20.0;
        private const double DIFF_THRESHOLD_MEDIUM = 10.0;
        private const double DIFF_THRESHOLD_SMALL = 5.0;
        private const double DIFF_THRESHOLD_TINY = 2.0;
        private const double DIFF_THRESHOLD_MINUTE = 1.0;

        // 对应增量步长（%）
        private const double STEP_HUGE = 10.0;
        private const double STEP_LARGE = 5.0;
        private const double STEP_MEDIUM = 2.0;
        private const double STEP_SMALL = 1.0;
        private const double STEP_TINY = 0.2;
        private const double STEP_MINUTE = 0.1;

        // 传感器一致性判定阈值（g）
        private const double SENSOR_CONSISTENCY_THRESHOLD = 5.0;

        /// <summary>
        /// 根据加速度差值计算强度增量（优化版）
        /// </summary>
        public static double GetIntensityIncrement(double diff)
        {
            double absDiff = Math.Abs(diff);
            double increment = 0;

            if (absDiff > DIFF_THRESHOLD_HUGE) increment = STEP_HUGE;
            else if (absDiff > DIFF_THRESHOLD_LARGE) increment = STEP_LARGE;
            else if (absDiff > DIFF_THRESHOLD_MEDIUM) increment = STEP_MEDIUM;
            else if (absDiff > DIFF_THRESHOLD_SMALL) increment = STEP_SMALL;
            else if (absDiff > DIFF_THRESHOLD_TINY) increment = STEP_TINY;
            else if (absDiff > DIFF_THRESHOLD_MINUTE) increment = STEP_MINUTE;

            return diff > 0 ? increment : -increment;
        }

        /// <summary>
        /// 综合计算有效加速度值（处理异常值）
        /// </summary>
        public static double CalculateEffectiveAcceleration(double[] v, int selector)
        {
            if (v == null || v.Length < 4) return -1;

            switch (selector)
            {
                case 1: return v[0];
                case 2:
                    return Math.Abs(v[0] - v[1]) <= SENSOR_CONSISTENCY_THRESHOLD ? (v[0] + v[1]) / 2.0 : -1;
                case 3:
                    return CalculateForThree(v[0], v[1], v[2]);
                case 4:
                    return CalculateForFour(v);
                default:
                    return -1;
            }
        }

        private static double CalculateForThree(double v1, double v2, double v3)
        {
            double[] vals = { v1, v2, v3 };
            // 检查任一值与另外两值均值的差
            for (int i = 0; i < 3; i++)
            {
                double otherMean = vals.Where((_, idx) => idx != i).Average();
                if (Math.Abs(vals[i] - otherMean) <= SENSOR_CONSISTENCY_THRESHOLD) return vals.Average();
            }
            // 否则找最接近的两个
            var pairs = new[] { (v1, v2), (v1, v3), (v2, v3) };
            var bestPair = pairs.OrderBy(p => Math.Abs(p.Item1 - p.Item2)).First();
            return (bestPair.Item1 + bestPair.Item2) / 2.0;
        }

        private static double CalculateForFour(double[] v)
        {
            // 情况1：剔除离群值
            for (int i = 0; i < 4; i++)
            {
                double otherMean = v.Where((_, idx) => idx != i).Average();
                if (Math.Abs(v[i] - otherMean) > SENSOR_CONSISTENCY_THRESHOLD) return otherMean;
            }

            // 情况2：互斥对检查 (01 vs 23, 02 vs 13, 03 vs 12)
            int[][] pairs = { new[] { 0, 1, 2, 3 }, new[] { 0, 2, 1, 3 }, new[] { 0, 3, 1, 2 } };
            foreach (var p in pairs)
            {
                double m1 = (v[p[0]] + v[p[1]]) / 2.0;
                double m2 = (v[p[2]] + v[p[3]]) / 2.0;
                if (Math.Abs(m1 - m2) >= SENSOR_CONSISTENCY_THRESHOLD) return -1;
            }

            return v.Average();
        }
    }
}