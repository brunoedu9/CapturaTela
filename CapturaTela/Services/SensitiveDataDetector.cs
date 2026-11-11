using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;

namespace CapturaTela.Services
{
    /// <summary>Dado sensível encontrado e a área dele na imagem.</summary>
    public sealed record SensitiveMatch(
        string Kind,
        Rect Bounds);


    /// <summary>
    /// Procura dados sensíveis no texto reconhecido pelo OCR:
    /// CPF, CNPJ, e-mail, telefone e cartão de crédito.
    ///
    /// Números sem formatação (só dígitos) passam pela validação
    /// dos dígitos verificadores (CPF/CNPJ) ou pelo algoritmo de
    /// Luhn (cartão), para não mascarar qualquer número comprido.
    /// </summary>
    public static class SensitiveDataDetector
    {
        private sealed record Rule(
            string Kind,
            Regex Pattern,
            Func<string, bool> IsValid);


        private static readonly Rule[] Rules =
        {
            new Rule(
                "e-mail",
                new Regex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9\-]+(?:\.[A-Za-z0-9\-]+)+", RegexOptions.CultureInvariant),
                _ => true),

            new Rule(
                "CNPJ",
                new Regex(@"(?<!\d)(?:\d{2}\.?\d{3}\.?\d{3}\s?/\s?\d{4}\s?-?\s?\d{2}|\d{14})(?!\d)", RegexOptions.CultureInvariant),
                match => match.Contains('/') || IsValidCnpj(Digits(match))),

            new Rule(
                "cartão",
                new Regex(@"(?<!\d)(?:\d[ \-]?){12,18}\d(?!\d)", RegexOptions.CultureInvariant),
                match => Digits(match).Length is >= 13 and <= 19 && IsValidLuhn(Digits(match))),

            new Rule(
                "CPF",
                new Regex(@"(?<!\d)(?:\d{3}\.\d{3}\.\d{3}\s?-\s?\d{2}|\d{11})(?!\d)", RegexOptions.CultureInvariant),
                match => match.Contains('.') || IsValidCpf(Digits(match))),

            new Rule(
                "telefone",
                new Regex(@"(?:\+?55\s?)?(?:\(\s?\d{2}\s?\)\s?(?:9\s?)?\d{4}\s?-?\s?\d{4}|(?<!\d)\d{2}\s(?:9\s?)?\d{4}\s?-\s?\d{4})(?!\d)", RegexOptions.CultureInvariant),
                _ => true)
        };


        public static List<SensitiveMatch> Find(
            IEnumerable<OcrLineInfo> lines)
        {
            List<SensitiveMatch> matches = new();

            foreach (OcrLineInfo line in lines)
            {
                if (line.Words.Count == 0)
                    continue;

                // Texto da linha e a posição de cada palavra nele
                StringBuilder text = new();
                List<(int Start, int End, Rect Bounds)> spans = new();

                foreach (OcrWordInfo word in line.Words)
                {
                    if (text.Length > 0)
                        text.Append(' ');

                    int start = text.Length;
                    text.Append(word.Text);

                    spans.Add((start, text.Length, word.Bounds));
                }

                string lineText = text.ToString();

                // Caracteres já usados por uma regra anterior
                bool[] used = new bool[lineText.Length];

                foreach (Rule rule in Rules)
                {
                    foreach (Match match in rule.Pattern.Matches(lineText))
                    {
                        int start = match.Index;
                        int end = match.Index + match.Length;

                        if (Enumerable.Range(start, match.Length).Any(i => used[i]))
                            continue;

                        if (!rule.IsValid(match.Value))
                            continue;

                        Rect bounds = Rect.Empty;

                        foreach (var span in spans)
                        {
                            if (span.End > start && span.Start < end)
                                bounds.Union(span.Bounds);
                        }

                        if (bounds.IsEmpty)
                            continue;

                        for (int i = start; i < end; i++)
                            used[i] = true;

                        matches.Add(new SensitiveMatch(rule.Kind, bounds));
                    }
                }
            }

            return matches;
        }


        /// <summary>Ex.: "2 CPF, 1 e-mail".</summary>
        public static string Summarize(
            IEnumerable<SensitiveMatch> matches)
        {
            return string.Join(
                ", ",
                matches
                    .GroupBy(m => m.Kind)
                    .Select(g => $"{g.Count()} {g.Key}"));
        }


        // =====================================================
        // VALIDAÇÕES
        // =====================================================

        private static string Digits(string value) =>
            new string(value.Where(char.IsDigit).ToArray());


        private static bool IsValidCpf(string cpf)
        {
            if (cpf.Length != 11 || cpf.Distinct().Count() == 1)
                return false;

            int[] d = cpf.Select(c => c - '0').ToArray();

            int first = 0;
            for (int i = 0; i < 9; i++)
                first += d[i] * (10 - i);

            first = first * 10 % 11 % 10;

            int second = 0;
            for (int i = 0; i < 10; i++)
                second += d[i] * (11 - i);

            second = second * 10 % 11 % 10;

            return d[9] == first && d[10] == second;
        }


        private static bool IsValidCnpj(string cnpj)
        {
            if (cnpj.Length != 14 || cnpj.Distinct().Count() == 1)
                return false;

            int[] d = cnpj.Select(c => c - '0').ToArray();

            int[] w1 = { 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2 };
            int[] w2 = { 6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2 };

            int sum = 0;
            for (int i = 0; i < 12; i++)
                sum += d[i] * w1[i];

            int first = sum % 11 < 2 ? 0 : 11 - sum % 11;

            sum = 0;
            for (int i = 0; i < 13; i++)
                sum += d[i] * w2[i];

            int second = sum % 11 < 2 ? 0 : 11 - sum % 11;

            return d[12] == first && d[13] == second;
        }


        private static bool IsValidLuhn(string number)
        {
            int sum = 0;
            bool doubleDigit = false;

            for (int i = number.Length - 1; i >= 0; i--)
            {
                int digit = number[i] - '0';

                if (doubleDigit)
                {
                    digit *= 2;

                    if (digit > 9)
                        digit -= 9;
                }

                sum += digit;
                doubleDigit = !doubleDigit;
            }

            return sum % 10 == 0;
        }
    }
}
