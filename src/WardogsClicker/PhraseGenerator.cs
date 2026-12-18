using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace WardogsClicker
{
    /// <summary>
    /// Генератор фраз для словесного режима по шаблонам из phrases.txt.
    /// Формат: секции [название], в [шаблоны] — заготовки с {подстановками}, в остальных — варианты.
    /// </summary>
    internal sealed class PhraseGenerator
    {
        private const string TemplatesSection = "шаблоны";
        private const string NameKey = "имя";
        private const int MaxDepth = 5;
        private const int RecentCount = 5;
        private const int MaxAttempts = 10;

        private static readonly Regex Placeholder = new Regex("\\{([^{}]+)\\}", RegexOptions.CultureInvariant);
        private static readonly Regex MultiSpace = new Regex("\\s{2,}", RegexOptions.CultureInvariant);
        private static readonly Regex SpaceBeforePunct = new Regex("\\s+([,.!?…:;])", RegexOptions.CultureInvariant);
        private static readonly Regex SentenceStart = new Regex("([.!?]\\s+)(\\p{Ll})", RegexOptions.CultureInvariant);
        private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

        private Dictionary<string, List<string>> sections = new Dictionary<string, List<string>>();
        private readonly List<string> recent = new List<string>();
        private readonly Random random = new Random();

        public static string FilePath
        {
            get { return Path.Combine(Settings.Dir, "phrases.txt"); }
        }

        /// <summary>Создать файл с дефолтными фразами, если его нет. Возвращает путь или null при ошибке.</summary>
        public static string EnsureFile()
        {
            try
            {
                string path = FilePath;
                if (!File.Exists(path))
                {
                    Directory.CreateDirectory(Settings.Dir);
                    // UTF-8 с BOM, чтобы Блокнот открыл русский текст правильно
                    string text = DefaultContent.Replace("\r\n", "\n").Replace("\n", "\r\n");
                    File.WriteAllText(path, text, new UTF8Encoding(true));
                }
                return path;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Перечитать файл. Если его нет, он битый или в нём нет шаблонов — встроенный дефолт.</summary>
        public void Load()
        {
            Dictionary<string, List<string>> parsed = null;
            try
            {
                string path = EnsureFile();
                if (path != null && File.Exists(path))
                    parsed = Parse(File.ReadAllLines(path, Encoding.UTF8));
            }
            catch
            {
                parsed = null;
            }

            if (parsed == null || !HasTemplates(parsed))
                parsed = Parse(DefaultContent.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None));

            sections = parsed;
            recent.Clear();
        }

        private static bool HasTemplates(Dictionary<string, List<string>> d)
        {
            List<string> t;
            return d.TryGetValue(TemplatesSection, out t) && t.Count > 0;
        }

        private static Dictionary<string, List<string>> Parse(string[] lines)
        {
            Dictionary<string, List<string>> result = new Dictionary<string, List<string>>();
            List<string> current = null;
            foreach (string raw in lines)
            {
                string line = raw.Trim().TrimStart('\uFEFF');
                if (line.Length == 0 || line[0] == '#') continue;
                if (line.Length > 2 && line[0] == '[' && line[line.Length - 1] == ']')
                {
                    string name = line.Substring(1, line.Length - 2).Trim().ToLowerInvariant();
                    if (!result.TryGetValue(name, out current))
                    {
                        current = new List<string>();
                        result[name] = current;
                    }
                    continue;
                }
                if (current != null) current.Add(line);
            }
            return result;
        }

        /// <summary>Новая фраза; name — кому (в дательном падеже). Старается не повторять последние 5.</summary>
        public string Next(string name)
        {
            if (!HasTemplates(sections)) Load();
            List<string> templates;
            if (!sections.TryGetValue(TemplatesSection, out templates) || templates.Count == 0) return null;

            string phrase = null;
            for (int attempt = 0; attempt < MaxAttempts; attempt++)
            {
                string template = templates[random.Next(templates.Count)];
                phrase = Cleanup(Expand(template, name, 0));
                if (phrase.Length > 0 && !recent.Contains(phrase)) break;
            }
            if (string.IsNullOrEmpty(phrase)) return null;

            recent.Add(phrase);
            while (recent.Count > RecentCount) recent.RemoveAt(0);
            return phrase;
        }

        private string Expand(string text, string name, int depth)
        {
            return Placeholder.Replace(text, delegate (Match m)
            {
                string key = m.Groups[1].Value.Trim().ToLowerInvariant();
                if (key == NameKey) return name ?? "";
                List<string> options;
                if (!sections.TryGetValue(key, out options) || options.Count == 0) return "";
                string value = options[random.Next(options.Count)];
                if (depth + 1 < MaxDepth) return Expand(value, name, depth + 1);
                return Placeholder.Replace(value, "");
            });
        }

        private static string Cleanup(string s)
        {
            s = MultiSpace.Replace(s, " ");
            s = SpaceBeforePunct.Replace(s, "$1");
            s = s.Trim().TrimStart(',', '.', ';', ':', ' ');
            if (s.Length == 0) return s;
            s = SentenceStart.Replace(s, delegate (Match m) { return m.Groups[1].Value + m.Groups[2].Value.ToUpper(Russian); });
            return char.ToUpper(s[0], Russian) + s.Substring(1);
        }

        private const string DefaultContent =
@"# Правь как хочешь: [шаблоны] — заготовки фраз, остальные секции — варианты для подстановки в {фигурные скобки}.
# {имя} — кому говорим (задаётся в настройках, уже в дательном падеже: «Игорю»).
# Варианты тоже могут содержать {подстановки}. Пустые строки и строки с # в начале игнорируются.
# Файл перечитывается при каждом включении словесного режима.

[шаблоны]
{междометие}… {обращение}, {просьба}
{обращение}, {комплимент}. {междометие}
{имя} сейчас будет хорошо… {просьба}
это всё {имя}, {обращение}. {обещание}
{междометие}, {просьба}, {обращение}
{комплимент}… {междометие}
{обещание}, {обращение}. {просьба}
{вопрос} {междометие}
{междометие}. {имя} нравится, когда {процесс}
ты знаешь, что нужно {имя}… {просьба}
{обращение}, {вопрос}
{междометие}… {процесс}… {междометие}

[обращение]
мой хороший
котик
мой быстрый
зайчик
мой кликер
сладкий
тигр
мой чемпион
солнышко
мой меткий

[междометие]
ммм
о да
ах
ох
ммм, да
м-м-м-м
ох, как хорошо
да-а-а
ой

[просьба]
не останавливайся
держи, не отпускай
ещё, ещё
жми сильнее
только не убирай палец
ещё немножко
вот так, вот так
кликай медленнее… нет, быстрее
не отпускай кнопку
давай вместе

[комплимент]
какой у тебя быстрый палец
ты так уверенно жмёшь
ты так метко попадаешь в зелёную кнопку
никто не кликает так, как ты
у тебя такой ритм
двадцать кликов в секунду, ты зверь
как ты нежно держишь кнопку
ты так горячо кликаешь
обожаю твою мышку
твой курсор сводит меня с ума

[обещание]
скоро мы залетим в зелёную команду вместе
ещё чуть-чуть, и мы в команде
сегодня зелёная команда будет нашей
я буду считать каждый клик
я никому не расскажу, сколько ты кликал
этот матч мы запомним надолго
после этого раунда тебе понадобится кофе
я буду ждать тебя в лобби

[процесс]
ты жмёшь на зелёную кнопку
ты не отпускаешь кнопку
курсор так дрожит
ты кликаешь в таком ритме
ты держишь клавишу
счётчик кликов растёт
ты так близко к зелёной команде

[вопрос]
тебе нравится, как я считаю клики?
ещё один раунд?
ты уже чувствуешь зелёную команду?
не устал палец?
хочешь быстрее?
можно я буду твоей кнопкой?
";
    }
}
