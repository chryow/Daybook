using System.Globalization;
using System.Text.RegularExpressions;
using Daybook.Core.Models;

namespace Daybook.Core.Services;

public static partial class InlineMathEvaluator
{
    private enum TokenKind
    {
        Number,
        Plus,
        Minus,
        Star,
        Slash,
        Caret,
        Percent,
        Of,
        LParen,
        RParen,
        End
    }

    private readonly record struct Token(TokenKind Kind, double Value = 0, bool HasShorthand = false);

    public static bool TryEvaluate(string? input, out MathEvalResult result)
    {
        result = new MathEvalResult(false, 0, string.Empty, string.Empty, "Empty expression");
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        string trimmed = input.Trim();
        if (trimmed.StartsWith('='))
        {
            trimmed = trimmed[1..].Trim();
        }

        if (string.IsNullOrEmpty(trimmed))
        {
            return false;
        }

        // Normalize well-formed thousand-separated numbers (e.g. 480,000 -> 480000).
        // Malformed commas remain and will cause tokenization to fail cleanly.
        bool hadGroupingComma = false;
        string normalized = ThousandGroupRegex().Replace(trimmed, match =>
        {
            hadGroupingComma = true;
            return match.Value.Replace(",", string.Empty);
        });

        if (!TryTokenize(normalized, out List<Token> tokens, out bool hasOperation))
        {
            result = new MathEvalResult(false, 0, string.Empty, string.Empty, "Invalid syntax");
            return false;
        }

        if (!hasOperation && !hadGroupingComma)
        {
            result = new MathEvalResult(false, 0, string.Empty, string.Empty, "Not a math expression");
            return false;
        }

        try
        {
            var parser = new Parser(tokens);
            double value = parser.ParseFullExpression();
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                result = new MathEvalResult(false, 0, string.Empty, string.Empty, "Result is undefined");
                return false;
            }

            // Normalize negative zero and tiny floating-point noise.
            if (Math.Abs(value) < 1e-12)
            {
                value = 0;
            }
            else
            {
                double rounded = Math.Round(value, 10);
                if (Math.Abs(value - rounded) < 1e-9)
                {
                    value = rounded;
                }
            }

            string display = FormatDisplay(value);
            string copy = FormatCopy(value);
            result = new MathEvalResult(true, value, display, copy);
            return true;
        }
        catch (Exception ex)
        {
            result = new MathEvalResult(false, 0, string.Empty, string.Empty, ex.Message);
            return false;
        }
    }

    private static string FormatDisplay(double value)
    {
        if (Math.Abs(value) >= 1e15)
        {
            return value.ToString("G10", CultureInfo.InvariantCulture);
        }

        return value.ToString("#,##0.######", CultureInfo.InvariantCulture);
    }

    private static string FormatCopy(double value)
    {
        if (Math.Abs(value) >= 1e15)
        {
            return value.ToString("G10", CultureInfo.InvariantCulture);
        }

        return value.ToString("0.######", CultureInfo.InvariantCulture);
    }

    private static bool TryTokenize(string input, out List<Token> tokens, out bool hasOperation)
    {
        tokens = new List<Token>();
        hasOperation = false;
        int i = 0;

        while (i < input.Length)
        {
            char c = input[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            if (char.IsDigit(c) || (c == '.' && i + 1 < input.Length && char.IsDigit(input[i + 1])))
            {
                int start = i;
                bool sawDot = false;
                while (i < input.Length && (char.IsDigit(input[i]) || input[i] == '.'))
                {
                    if (input[i] == '.')
                    {
                        if (sawDot) return false;
                        sawDot = true;
                    }
                    i++;
                }

                if (!double.TryParse(input[start..i], NumberStyles.Float, CultureInfo.InvariantCulture, out double num))
                {
                    return false;
                }

                bool hasShorthand = false;
                if (i < input.Length && char.IsLetter(input[i]))
                {
                    // Only allow single-letter k/m/b shorthand not followed by another letter (so "25min" or "7pm" fails cleanly).
                    if (i + 1 < input.Length && char.IsLetter(input[i + 1]))
                    {
                        return false;
                    }

                    char suffix = char.ToLowerInvariant(input[i]);
                    switch (suffix)
                    {
                        case 'k':
                            num *= 1_000d;
                            hasShorthand = true;
                            hasOperation = true;
                            i++;
                            break;
                        case 'm':
                            num *= 1_000_000d;
                            hasShorthand = true;
                            hasOperation = true;
                            i++;
                            break;
                        case 'b':
                            num *= 1_000_000_000d;
                            hasShorthand = true;
                            hasOperation = true;
                            i++;
                            break;
                        default:
                            return false;
                    }
                }

                tokens.Add(new Token(TokenKind.Number, num, hasShorthand));
                continue;
            }

            if (char.IsLetter(c))
            {
                int start = i;
                while (i < input.Length && char.IsLetter(input[i]))
                {
                    i++;
                }

                string word = input[start..i];
                if (word.Equals("of", StringComparison.OrdinalIgnoreCase))
                {
                    tokens.Add(new Token(TokenKind.Of));
                    hasOperation = true;
                    continue;
                }

                return false;
            }

            switch (c)
            {
                case '+':
                    tokens.Add(new Token(TokenKind.Plus));
                    hasOperation = true;
                    i++;
                    break;
                case '-':
                case '−':
                    tokens.Add(new Token(TokenKind.Minus));
                    hasOperation = true;
                    i++;
                    break;
                case '*':
                case '×':
                    tokens.Add(new Token(TokenKind.Star));
                    hasOperation = true;
                    i++;
                    break;
                case '/':
                case '÷':
                    tokens.Add(new Token(TokenKind.Slash));
                    hasOperation = true;
                    i++;
                    break;
                case '^':
                    tokens.Add(new Token(TokenKind.Caret));
                    hasOperation = true;
                    i++;
                    break;
                case '%':
                    tokens.Add(new Token(TokenKind.Percent));
                    hasOperation = true;
                    i++;
                    break;
                case '(':
                    tokens.Add(new Token(TokenKind.LParen));
                    hasOperation = true;
                    i++;
                    break;
                case ')':
                    tokens.Add(new Token(TokenKind.RParen));
                    hasOperation = true;
                    i++;
                    break;
                default:
                    return false;
            }
        }

        if (tokens.Count == 0)
        {
            return false;
        }

        tokens.Add(new Token(TokenKind.End));
        return true;
    }

    private sealed class Parser
    {
        private readonly List<Token> _tokens;
        private int _pos;

        public Parser(List<Token> tokens)
        {
            _tokens = tokens;
        }

        private Token Current => _tokens[_pos];

        public double ParseFullExpression()
        {
            double value = ParseExpression(out bool isPercent);
            if (isPercent)
            {
                value /= 100.0;
            }

            if (Current.Kind != TokenKind.End)
            {
                throw new FormatException("Unexpected trailing token.");
            }

            return value;
        }

        private double ParseExpression(out bool isTopPercent)
        {
            double left = ParseTerm(out bool leftPercent);
            bool hasAdditive = false;

            while (Current.Kind is TokenKind.Plus or TokenKind.Minus)
            {
                hasAdditive = true;
                if (leftPercent)
                {
                    left /= 100.0;
                    leftPercent = false;
                }

                TokenKind op = Current.Kind;
                _pos++;

                double right = ParseTerm(out bool rightPercent);
                if (rightPercent)
                {
                    left = op == TokenKind.Plus
                        ? left * (1.0 + (right / 100.0))
                        : left * (1.0 - (right / 100.0));
                }
                else
                {
                    left = op == TokenKind.Plus ? left + right : left - right;
                }
            }

            isTopPercent = !hasAdditive && leftPercent;
            return left;
        }

        private double ParseTerm(out bool isRawPercent)
        {
            double left = ParsePower(out bool leftPercent);

            if (leftPercent && Current.Kind == TokenKind.Of)
            {
                _pos++;
                double target = ParseTerm(out bool targetPercent);
                if (targetPercent)
                {
                    target /= 100.0;
                }

                isRawPercent = false;
                return (left / 100.0) * target;
            }

            while (Current.Kind is TokenKind.Star or TokenKind.Slash)
            {
                if (leftPercent)
                {
                    left /= 100.0;
                    leftPercent = false;
                }

                TokenKind op = Current.Kind;
                _pos++;

                double right = ParsePower(out bool rightPercent);
                if (rightPercent)
                {
                    right /= 100.0;
                }

                if (op == TokenKind.Slash)
                {
                    if (Math.Abs(right) < 1e-15)
                    {
                        throw new DivideByZeroException("Division by zero.");
                    }

                    left /= right;
                }
                else
                {
                    left *= right;
                }
            }

            isRawPercent = leftPercent;
            return left;
        }

        private double ParsePower(out bool isPercent)
        {
            double left = ParseUnary(out isPercent);
            if (Current.Kind == TokenKind.Caret)
            {
                if (isPercent)
                {
                    left /= 100.0;
                    isPercent = false;
                }

                _pos++;
                double exponent = ParsePower(out bool expPercent);
                if (expPercent)
                {
                    exponent /= 100.0;
                }

                return Math.Pow(left, exponent);
            }

            return left;
        }

        private double ParseUnary(out bool isPercent)
        {
            if (Current.Kind == TokenKind.Plus)
            {
                _pos++;
                return ParseUnary(out isPercent);
            }

            if (Current.Kind == TokenKind.Minus)
            {
                _pos++;
                return -ParseUnary(out isPercent);
            }

            return ParsePrimary(out isPercent);
        }

        private double ParsePrimary(out bool isPercent)
        {
            isPercent = false;
            if (Current.Kind == TokenKind.Number)
            {
                double val = Current.Value;
                _pos++;
                if (Current.Kind == TokenKind.Percent)
                {
                    _pos++;
                    isPercent = true;
                }

                return val;
            }

            if (Current.Kind == TokenKind.LParen)
            {
                _pos++;
                double val = ParseExpression(out bool innerPercent);
                if (innerPercent)
                {
                    val /= 100.0;
                }

                if (Current.Kind != TokenKind.RParen)
                {
                    throw new FormatException("Missing closing parenthesis.");
                }

                _pos++;
                if (Current.Kind == TokenKind.Percent)
                {
                    _pos++;
                    isPercent = true;
                }

                return val;
            }

            throw new FormatException("Expected number or parenthesis.");
        }
    }

    [GeneratedRegex(@"\b\d{1,3}(?:,\d{3})+(?:\.\d+)?\b")]
    private static partial Regex ThousandGroupRegex();
}
