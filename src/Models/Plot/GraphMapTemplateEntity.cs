using GeoChemistryNexus.Helpers;
using LiteDB;
using System;
using System.Collections.Generic;

namespace GeoChemistryNexus.Models
{
    public class GraphMapTemplateEntity
    {
        // --- 索引与身份区 ---
        
        /// <summary>
        /// 主键 ID，使用 GUID
        /// 生成规则：使用 GraphMapPath 生成确定性 UUID (UUID v5)，确保同一模板路径生成的 Guid 始终一致
        /// </summary>
        [BsonId]
        public Guid Id { get; set; }

        /// <summary>
        /// 原有的路径标识符，例如 "Igneous/TAS_Diagram"
        /// 作为生成 Id 的种子
        /// </summary>
        public string GraphMapPath { get; set; } = string.Empty;

        /// <summary>
        /// 文件哈希，用于版本比对 (MD5)
        /// 计算源为 Content 序列化后的 JSON 字符串
        /// </summary>
        public string FileHash { get; set; } = string.Empty;

        /// <summary>
        /// 是否为用户自定义模板 (true: 用户创建/另存; false: 系统内置)
        /// </summary>
        public bool IsCustom { get; set; }

        /// <summary>
        /// 是否为新模板 (true: 已转换为内置模板但尚未推送到服务器; false: 已推送或旧模板)
        /// </summary>
        public bool IsNewTemplate { get; set; }

        /// <summary>
        /// 最后修改时间
        /// </summary>
        public DateTime LastModified { get; set; }

        // --- 轻量元数据区 (用于列表展示) ---

        /// <summary>
        /// 模板名称
        /// </summary>
        public string Name { get; set; } = string.Empty;
        
        /// <summary>
        /// 模板分类层级信息
        /// 从 Content.NodeList 映射而来，用于快速构建分类树
        /// </summary>
        public LocalizedString NodeList { get; set; } = new();
        
        public string TemplateType { get; set; } = string.Empty; // "Cartesian" or "Ternary"
        public string Version { get; set; } = ContentVersionHelper.DefaultVersion;

        // --- 重量级数据区 (Payload) ---

        /// <summary>
        /// 完整的绘图模板数据 (包含点、线、坐标轴、脚本等所有细节)
        /// 对应原 .json 文件内容
        /// 仅在打开模板时加载
        /// </summary>
        public GraphMapTemplate? Content { get; set; }

        private bool? _isInstalledOverride;

        /// <summary>
        /// 本地是否已有模板内容（已安装）。官方目录占位记录没有 Content。
        /// 完整实体按 Content 计算；摘要查询不加载 Content，由数据库服务在投影时写入。
        /// 不入库。
        /// </summary>
        [BsonIgnore]
        [System.Text.Json.Serialization.JsonIgnore]
        public bool IsInstalled
        {
            get => _isInstalledOverride ?? Content != null;
            set => _isInstalledOverride = value;
        }

        // --- 附属资源区 ---

        /// <summary>
        /// 多语言帮助文档内容
        /// Key: 语言代码 (如 "zh-CN", "en-US")
        /// Value: RTF 文本内容
        /// </summary>
        public Dictionary<string, string> HelpDocuments { get; set; } = new Dictionary<string, string>();

        /// <summary>
        /// 模板状态：NOT_INSTALLED, UP_TO_DATE, OUTDATED
        /// </summary>
        public string? Status { get; set; }

        /// <summary>
        /// 是否收藏
        /// </summary>
        public bool IsFavorite { get; set; } = false;

        /// <summary>
        /// 开发者本地编辑后待发布标记
        /// </summary>
        public bool PendingPublish { get; set; }

        /// <summary>
        /// 官方模板被本地编辑后置为 true：在发布或重新下载前强制显示“可更新”，
        /// 不受 FileHash 与服务器哈希比较结果影响。
        /// </summary>
        public bool ForceOutdated { get; set; }

        /// <summary>
        /// 安装（下载）时服务器给出的内容哈希，用于与服务器当前哈希比较判定更新。
        /// 与 FileHash（本地内容哈希，用于发布比对）分开保存，避免两种口径互相污染。
        /// 旧数据为空时回退到 FileHash。
        /// </summary>
        public string InstalledServerHash { get; set; } = string.Empty;
    }
}
