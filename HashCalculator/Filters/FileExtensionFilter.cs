using System;
using System.Collections.Generic;
using System.Windows.Controls;

namespace HashCalculator
{
    internal class FileExtensionFilter : AbsHashViewFilter
    {
        private static readonly char[] separators = new char[] { ',', '，', ';', '；', '|', ' ', '\t', '\r', '\n' };

        public override ContentControl UserInterface { get; }

        public override string Display => "文件类型";

        public override string Description => "按文件扩展名筛选，多个扩展名可用逗号、分号或空格分隔。";

        public override object Param { get; set; }

        public override object[] Items { get; set; }

        public string Pattern { get; set; }

        public bool IgnoreCase { get; set; } = true;

        public FileExtensionFilter()
        {
            this.UserInterface = new FileExtensionFilterCtrl(this);
        }

        private static string NormalizeExtension(string token)
        {
            token = token.Trim().Trim('"', '\'');
            if (token.StartsWith("*."))
            {
                token = token.Substring(1);
            }
            if (token.Length == 0 || token == "." || token == "*" || token == ".*")
            {
                return null;
            }
            if (!token.StartsWith("."))
            {
                token = "." + token;
            }
            return token;
        }

        public override void FilterObjects(IEnumerable<HashViewModel> models)
        {
            if (models == null || string.IsNullOrWhiteSpace(this.Pattern))
            {
                return;
            }
            StringComparison comparison = this.IgnoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            List<string> extensions = new List<string>();
            HashSet<string> dedup = new HashSet<string>(this.IgnoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
            foreach (string token in this.Pattern.Split(separators, StringSplitOptions.RemoveEmptyEntries))
            {
                string extension = NormalizeExtension(token);
                if (extension != null && dedup.Add(extension))
                {
                    extensions.Add(extension);
                }
            }
            if (extensions.Count == 0)
            {
                return;
            }
            foreach (HashViewModel model in models)
            {
                if (!model.Matched)
                {
                    continue;
                }
                bool matched = false;
                foreach (string extension in extensions)
                {
                    if (model.FileName != null && model.FileName.EndsWith(extension, comparison))
                    {
                        matched = true;
                        break;
                    }
                }
                if (!matched)
                {
                    model.Matched = false;
                }
            }
        }
    }
}
