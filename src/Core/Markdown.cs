using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace PeglinModHub.Core
{
    public enum BlockKind
    {
        Heading,
        Text,
        Bullet,
        Code,
        Picture
    }

    /// <summary>One paragraph, heading or list item, as plain text.</summary>
    public sealed class Block
    {
        public BlockKind Kind;

        /// <summary>A heading's level (1 is the biggest), or how far a list item is indented (0 is not at all).</summary>
        public int Level;
        public string Text;

        /// <summary>Where a picture is fetched from.</summary>
        public string Address;

        /// <summary>The parts of the text that can be clicked, in order.</summary>
        public List<TextLink> Links = new List<TextLink>();
    }

    public sealed class TextLink
    {
        public int Start, Length;
        public string Address;
    }

    /// <summary>Turns a mod's readme or changelog into plain blocks of text the game can draw, and pictures.</summary>
    public static class Markdown
    {
        /// <summary>Enough for any sensible readme, without a huge one stalling the game.</summary>
        public const int MaxBlocks = 300;
        private const int MaxBlockLength = 2000;
        public const int MaxPictures = 20;

        private static readonly TimeSpan Limit = TimeSpan.FromSeconds(1);
        private static readonly Regex Heading = Make(@"^ {0,3}(#{1,6})\s+(.*?)\s*#*$");
        private static readonly Regex Item = Make(@"^(\s*)([-*+]|\d{1,3}[.)])\s+(.*)$");
        private static readonly Regex Fence = Make(@"^\s*(```|~~~)");
        private static readonly Regex Rule = Make(@"^\s*([-*_=])(\s*\1){2,}\s*$");
        private static readonly Regex TableRule = Make(@"^[\s|:-]*-[\s|:-]*$");
        private static readonly Regex Comment = Make(@"<!--.*?-->", RegexOptions.Singleline);
        private static readonly Regex Picture = Make(@"!\[[^\]]*\]\(\s*<?([^)\s>]*)[^)]*\)|<img\b[^<>]*?\bsrc\s*=\s*[""']([^""'<>]*)[""'][^<>]*>", RegexOptions.IgnoreCase);
        private static readonly Regex LinkedPicture = Make(@"\[\s*(!\[[^\]]*\]\([^)]*\))\s*\]\([^)]*\)");
        // [text](address), <address>, or an address on its own, less any punctuation after it.
        private static readonly Regex Link = Make(@"\[([^\]]*)\]\(\s*<?([^)\s>]*)[^)]*\)|<(https?://[^<>\s]+)>|(?<![\w""'=/])(https?://[^\s<>()\[\]*`""]*[^\s<>()\[\]*`"".,;:!?'_])", RegexOptions.IgnoreCase);
        private static readonly Regex Tag = Make(@"</?[A-Za-z][^<>]*>");
        private static readonly Regex Strong = Make(@"(\*\*|__)(?=\S)(.+?)(?<=\S)\1");
        private static readonly Regex Stars = Make(@"\*(?=\S)([^*]+?)(?<=\S)\*");
        private static readonly Regex Underscores = Make(@"(?<!\w)_(?=\S)([^_]+?)(?<=\S)_(?!\w)");
        private static readonly Regex Spaces = Make(@"\s+");

        // Mark a link's text while the marks around it are taken out. They're characters no font or page uses.
        private const char LinkStart = '\uE000', LinkEnd = '\uE001';

        private static Regex Make(string pattern, RegexOptions options = RegexOptions.None) => new Regex(pattern, options | RegexOptions.CultureInvariant, Limit);

        public static List<Block> Parse(string text)
        {
            var blocks = new List<Block>();
            Block open = null;
            bool code = false;

            void Add(BlockKind kind, int level, string content)
            {
                open = new Block { Kind = kind, Level = level, Text = content };
                blocks.Add(open);
            }

            text = Comment.Replace((text ?? "").Replace("\r", ""), "");
            foreach (string line in text.Split('\n'))
            {
                if (blocks.Count >= MaxBlocks) break;
                if (Fence.IsMatch(line))
                {
                    code = !code;
                    open = null;
                    continue;
                }
                if (code)
                {
                    if (open == null) Add(BlockKind.Code, 0, line);
                    else if (open.Text.Length < MaxBlockLength * 2) open.Text += "\n" + line;
                    continue;
                }
                if (line.Trim().Length == 0)
                {
                    open = null;
                    continue;
                }
                Match heading = Heading.Match(line);
                if (heading.Success)
                {
                    Add(BlockKind.Heading, heading.Groups[1].Length, heading.Groups[2].Value);
                    open = null;
                    continue;
                }
                if (line.TrimStart().StartsWith("|", StringComparison.Ordinal))
                {
                    open = null;
                    if (!TableRule.IsMatch(line)) Add(BlockKind.Text, 0, string.Join(" - ", line.Trim().Trim('|').Split('|').Select(c => c.Trim()).Where(c => c.Length > 0)));
                    open = null;
                    continue;
                }
                if (Rule.IsMatch(line))
                {
                    open = null;
                    continue;
                }
                Match item = Item.Match(line);
                if (item.Success)
                {
                    string mark = item.Groups[2].Value;
                    int indent = item.Groups[1].Value.Replace("\t", "    ").Length;
                    Add(BlockKind.Bullet, Math.Min(3, indent / 2), (char.IsDigit(mark[0]) ? mark : "-") + " " + item.Groups[3].Value);
                    continue;
                }
                string plain = line.Trim().TrimStart('>').Trim();
                if (open == null) Add(BlockKind.Text, 0, plain);
                else if (open.Text.Length < MaxBlockLength * 2) open.Text += " " + plain;
            }

            blocks = SplitPictures(blocks);
            foreach (Block b in blocks.Where(b => b.Kind != BlockKind.Picture))
            {
                if (b.Kind == BlockKind.Code) b.Text = b.Text.Trim('\n');
                else MakePlain(b);
                if (b.Text.Length <= MaxBlockLength) continue;
                b.Text = b.Text.Substring(0, MaxBlockLength) + "...";
                b.Links.RemoveAll(l => l.Start + l.Length > MaxBlockLength);
            }
            // What was only a picture or a tag is empty by now.
            blocks.RemoveAll(b => b.Kind != BlockKind.Picture && b.Text.Trim().Trim('-').Trim().Length == 0);
            return blocks;
        }

        /// <summary>
        /// Gives each picture its own block, between the text before and after it. Ones that can't be shown, such as the
        /// little badges some pages have, are left out.
        /// </summary>
        private static List<Block> SplitPictures(List<Block> blocks)
        {
            var split = new List<Block>();
            int pictures = 0;
            foreach (Block b in blocks)
            {
                if (b.Kind == BlockKind.Code || b.Text.Length > MaxBlockLength * 2 || (b.Text.IndexOf("![", StringComparison.Ordinal) < 0 && b.Text.IndexOf("<img", StringComparison.OrdinalIgnoreCase) < 0))
                {
                    split.Add(b);
                    continue;
                }
                try
                {
                    var parts = new List<Block>();
                    string text = LinkedPicture.Replace(b.Text, "$1");
                    int from = 0;
                    foreach (Match m in Picture.Matches(text))
                    {
                        string address = PictureFile.Address(WebUtility.HtmlDecode(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value));
                        if (address == null || pictures + parts.Count(p => p.Kind == BlockKind.Picture) >= MaxPictures) continue;
                        parts.Add(new Block { Kind = b.Kind, Level = b.Level, Text = text.Substring(from, m.Index - from) });
                        parts.Add(new Block { Kind = BlockKind.Picture, Text = "", Address = address });
                        from = m.Index + m.Length;
                    }
                    parts.Add(new Block { Kind = b.Kind, Level = b.Level, Text = text.Substring(from) });
                    pictures += parts.Count(p => p.Kind == BlockKind.Picture);
                    split.AddRange(parts);
                }
                catch (RegexMatchTimeoutException)
                {
                    split.Add(b);
                }
            }
            return split;
        }

        /// <summary>Takes out markdown's marks, noting where the links are.</summary>
        private static void MakePlain(Block block)
        {
            var addresses = new List<string>();
            string marked = Plain(block.Text.Replace(LinkStart.ToString(), "").Replace(LinkEnd.ToString(), ""), addresses);
            var text = new StringBuilder();
            int start = 0, next = 0;
            foreach (char c in marked)
            {
                if (c == LinkStart) start = text.Length;
                else if (c != LinkEnd) text.Append(c);
                else if (next < addresses.Count)
                {
                    if (text.Length > start) block.Links.Add(new TextLink { Start = start, Length = text.Length - start, Address = addresses[next] });
                    next++;
                }
            }
            block.Text = text.ToString();
        }

        /// <param name="addresses">Filled with where each marked link goes, in order.</param>
        private static string Plain(string text, List<string> addresses)
        {
            if (text.Length > MaxBlockLength * 2) text = text.Substring(0, MaxBlockLength * 2);
            try
            {
                text = Picture.Replace(text, "");
                text = Link.Replace(text, m =>
                {
                    string shown = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[3].Success ? m.Groups[3].Value : m.Groups[4].Value;
                    string address = PageLink.Address(WebUtility.HtmlDecode(m.Groups[2].Success ? m.Groups[2].Value : shown));
                    if (address == null || shown.Trim().Length == 0) return shown;
                    addresses.Add(address);
                    return LinkStart + shown + LinkEnd;
                });
                text = Tag.Replace(text, " ");
                text = Strong.Replace(text, "$2");
                text = Stars.Replace(text, "$1");
                text = Underscores.Replace(text, "$1");
            }
            catch (RegexMatchTimeoutException)
            {
                // Shown with its marks instead.
            }
            text = text.Replace("`", "").Replace("\\_", "_").Replace("\\*", "*");
            return Spaces.Replace(WebUtility.HtmlDecode(text), " ").Trim();
        }
    }
}
