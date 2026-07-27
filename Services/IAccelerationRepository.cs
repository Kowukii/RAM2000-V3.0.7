using System.Collections.Generic;
using System.Threading.Tasks;
using RAM100_PRISM_2.Models;

namespace RAM100_PRISM_2.Services
{
    /// <summary>
    /// 加速度数据只读仓储接口，提供序列查询和加速度数据检索功能
    /// </summary>
    public interface IAccelerationRepository
    {
        /// <summary>数据库文件路径</summary>
        string DatabasePath { get; }

        /// <summary>数据库文件是否存在</summary>
        bool DatabaseExists { get; }

        /// <summary>获取所有实验序列（仅包含有数据的序列）</summary>
        Task<List<SequenceModel>> GetSequencesAsync();

        /// <summary>获取指定序列的分页加速度数据，同时返回总记录数</summary>
        Task<(List<AccelerationData> data, int total)> GetPagedDataAsync(long sequenceId, int page, int pageSize);

        /// <summary>获取指定序列的采样数据（用于图表显示）</summary>
        Task<List<AccelerationData>> GetSampledDataAsync(long sequenceId, int skipFactor);

        /// <summary>获取指定序列的数据总条数</summary>
        Task<long> GetDataCountAsync(long sequenceId);
    }
}
