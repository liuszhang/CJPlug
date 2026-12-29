using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CJ.Plug.Models.LogModels
{
    public class LogModel
    {
        public int Id { get; set; }
        public string? Name { get; set; }
        public string? Description { get; set; }
        public string? Type { get; set; }
        public string? Author { get; set; }
        public string? Date { get; set; }
        /// <summary>SignalR CommonLog 的接收者（PDZId）；为空表示全局日志，用于刷新后按 PDZ 恢复历史。</summary>
        public string? Receiver { get; set; }
    }
}
