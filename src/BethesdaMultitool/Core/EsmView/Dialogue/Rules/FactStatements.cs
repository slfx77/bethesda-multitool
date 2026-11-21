using System.Collections.Immutable;

namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     What is stated about one quantity (<see cref="QuantityKey" />), by THE FACT RULE of DIALOGUE-SYSTEM-RE
///     DESIGN-WALK-R3 (its fix list M2, the reviewer's rule taken word for word): "a fact is a statement about a
///     QUANTITY (function, both parameters, Run On, reference; the Subject is this conversation's speaker), kept as its
///     (operator, value) statements; every test of that quantity is decided when the statements decide it". No value is
///     derived beyond the statements: the values they allow are an interval of reals with points left out, and a test
///     holds when every allowed value passes it, does not hold when none does, and is open otherwise.
///     <c>{x == 2}</c> decides <c>x &lt; 2</c> as not holding; <c>{x != 0}</c> leaves <c>x == 1</c> open;
///     <c>{x &gt;= 5}</c> decides <c>x &gt; 4</c> and leaves <c>x == 5</c> open. In NV-ANSWER (W1) only the case
///     split states anything (CaseSplit: it supposes each outcome of an open test); a person states nothing.
/// </summary>
internal sealed record FactStatements(ImmutableList<(string Operator, float Value)> Statements)
{
    /// <summary>Nothing stated.</summary>
    internal static FactStatements Empty { get; } = new(ImmutableList<(string Operator, float Value)>.Empty);

    /// <summary>The operator that holds exactly when <paramref name="op" /> does not; null for another
    ///     operator.</summary>
    internal static string? Negation(string op) => op switch
    {
        "==" => "!=",
        "!=" => "==",
        ">" => "<=",
        "<=" => ">",
        ">=" => "<",
        "<" => ">=",
        _ => null
    };

    /// <summary>These statements and one more.</summary>
    internal FactStatements With(string op, float value)
    {
        ArgumentNullException.ThrowIfNull(op);
        if (Negation(op) is null)
        {
            throw new ArgumentException("A statement takes one of the six comparison operators.", nameof(op));
        }

        return new FactStatements(Statements.Add((op, value)));
    }

    /// <summary>
    ///     Whether the test <c>x op value</c> holds for every value the statements allow (true), for none (false), or
    ///     for some only (null, open). Null for an operator that is not one of the six.
    /// </summary>
    internal bool? Decide(string op, float value)
    {
        ArgumentNullException.ThrowIfNull(op);
        if (Negation(op) is not { } negation)
        {
            return null;
        }

        var allowed = Allowed();
        if (allowed.AllPass(op, value))
        {
            return true;
        }

        if (allowed.AllPass(negation, value))
        {
            return false;
        }

        return null;
    }

    /// <summary>The values the statements allow: an interval with its ends open or closed, less some points.</summary>
    private ValueSet Allowed()
    {
        var range = new ValueSet(double.NegativeInfinity, false, double.PositiveInfinity, false, []);
        foreach (var (op, value) in Statements)
        {
            var v = (double)value;
            range = op switch
            {
                "==" => range.Above(v, false).Below(v, false),
                "!=" => range with { Excluded = range.Excluded.Add(v) },
                ">" => range.Above(v, true),
                ">=" => range.Above(v, false),
                "<" => range.Below(v, true),
                "<=" => range.Below(v, false),
                _ => range
            };
        }

        return range;
    }

    /// <summary>The interval from Low to High (each end strict or not), less the Excluded points.</summary>
    private readonly record struct ValueSet(double Low, bool LowStrict, double High, bool HighStrict,
        ImmutableHashSet<double> Excluded)
    {
        internal ValueSet Above(double v, bool strict)
        {
            if (v > Low || (v == Low && strict))
            {
                return this with { Low = v, LowStrict = strict };
            }

            return this;
        }

        internal ValueSet Below(double v, bool strict)
        {
            if (v < High || (v == High && strict))
            {
                return this with { High = v, HighStrict = strict };
            }

            return this;
        }

        /// <summary>Whether every allowed value x passes <c>x op w</c>.</summary>
        internal bool AllPass(string op, double w) => op switch
        {
            "==" => IsPoint && Low == w,
            "!=" => !Allows(w),
            ">" => Low > w || (Low == w && (LowStrict || Excluded.Contains(w))),
            ">=" => Low >= w,
            "<" => High < w || (High == w && (HighStrict || Excluded.Contains(w))),
            "<=" => High <= w,
            _ => false
        };

        private bool IsPoint => Low == High && !LowStrict && !HighStrict && !Excluded.Contains(Low);

        private bool Allows(double w) =>
            (Low < w || (Low == w && !LowStrict)) && (w < High || (w == High && !HighStrict)) &&
            !Excluded.Contains(w);
    }
}
