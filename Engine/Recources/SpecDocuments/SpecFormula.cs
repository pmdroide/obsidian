using System.Globalization;

namespace Engine.Recources.SpecDocuments
{
    /// <summary>
    /// The formulas a spec may use in place of a number: "=seatHeight - 0.05". Numbers, parameter names,
    /// + - * / ( ), min and max. Nothing else, so a formula can never run code.
    /// </summary>
    public static class SpecFormula
    {
        private const int MaxLength = 256;

        public static bool TryEvaluate(string formula, IReadOnlyDictionary<string, double> values,
            out double result, out string error)
        {
            result = 0;
            error = null;
            string text = formula ?? "";
            if (text.StartsWith("=")) text = text.Substring(1);
            if (text.Length > MaxLength)
            {
                error = "formula is longer than " + MaxLength + " characters";
                return false;
            }

            var parser = new Parser(text, values);
            result = parser.Expression();
            parser.SkipSpaces();
            if (parser.Error == null && !parser.AtEnd) parser.Fail("unexpected '" + parser.Rest + "'");
            if (parser.Error == null && !double.IsFinite(result)) parser.Fail("the result is not a finite number");
            error = parser.Error;
            return error == null;
        }

        private sealed class Parser
        {
            private readonly string _text;
            private readonly IReadOnlyDictionary<string, double> _values;
            private int _at;
            private int _depth;
            public string Error;

            public Parser(string text, IReadOnlyDictionary<string, double> values)
            {
                _text = text;
                _values = values;
            }

            public bool AtEnd => _at >= _text.Length;
            public string Rest => _text.Substring(_at);

            public void Fail(string message)
            {
                Error ??= message;
                _at = _text.Length;
            }

            public void SkipSpaces()
            {
                while (_at < _text.Length && char.IsWhiteSpace(_text[_at])) _at++;
            }

            private bool Take(char c)
            {
                SkipSpaces();
                if (_at >= _text.Length || _text[_at] != c) return false;
                _at++;
                return true;
            }

            public double Expression()
            {
                double value = Term();
                while (Error == null)
                {
                    if (Take('+')) value += Term();
                    else if (Take('-')) value -= Term();
                    else break;
                }
                return value;
            }

            private double Term()
            {
                double value = Factor();
                while (Error == null)
                {
                    if (Take('*')) value *= Factor();
                    else if (Take('/'))
                    {
                        double divisor = Factor();
                        if (Error == null && divisor == 0) Fail("division by zero");
                        else value /= divisor;
                    }
                    else break;
                }
                return value;
            }

            private double Factor()
            {
                if (++_depth > 32)
                {
                    Fail("formula is nested too deeply");
                    return 0;
                }
                double value = Atom();
                _depth--;
                return value;
            }

            private double Atom()
            {
                if (Take('-')) return -Factor();
                if (Take('+')) return Factor();
                if (Take('('))
                {
                    double inner = Expression();
                    if (!Take(')')) Fail("missing ')'");
                    return inner;
                }

                SkipSpaces();
                if (_at >= _text.Length)
                {
                    Fail("the formula ends too early");
                    return 0;
                }

                char c = _text[_at];
                if (char.IsDigit(c) || c == '.')
                {
                    int start = _at;
                    while (_at < _text.Length && (char.IsDigit(_text[_at]) || _text[_at] == '.')) _at++;
                    string number = _text.Substring(start, _at - start);
                    if (double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
                        return parsed;
                    Fail("'" + number + "' is not a number");
                    return 0;
                }

                if (char.IsLetter(c) || c == '_')
                {
                    int start = _at;
                    while (_at < _text.Length && (char.IsLetterOrDigit(_text[_at]) || _text[_at] == '_')) _at++;
                    string name = _text.Substring(start, _at - start);
                    if (Take('(')) return Call(name);
                    if (_values != null && _values.TryGetValue(name, out double value)) return value;
                    Fail("unknown name '" + name + "'" + SpecReader.DidYouMean(name, _values?.Keys));
                    return 0;
                }

                Fail("unexpected '" + c + "'");
                return 0;
            }

            private double Call(string function)
            {
                if (function != "min" && function != "max")
                {
                    Fail("unknown function '" + function + "' (only min and max)");
                    return 0;
                }

                double value = Expression();
                while (Error == null && Take(','))
                {
                    double next = Expression();
                    value = function == "min" ? Math.Min(value, next) : Math.Max(value, next);
                }
                if (!Take(')')) Fail("missing ')'");
                return value;
            }
        }
    }
}
