using System;
using System.Reflection;

namespace Disasters
{
    /// <summary>The Cheats Menu's "No knockout", read from that mod when it is installed; there is no dependency on it. Its
    /// rule class is internal, so it is bound once by reflection and then asked about once a second. When the mod isn't there
    /// or has changed, the answer is off and the log says so once.</summary>
    internal sealed class NoKnockoutRule
    {
        private const double Every = 1;
        private readonly Action<string> _say;
        private Func<Type> _rules;
        private Func<bool> _ask;
        private bool _bound, _on;
        private double _next;

        /// <param name="rules">The Cheats Menu's rule class, or null when it isn't installed.</param>
        internal NoKnockoutRule(Func<Type> rules, Action<string> say)
        {
            _rules = rules;
            _say = say;
        }

        /// <summary>Asks another class from the next call on; the self-test stands one in for the Cheats Menu.</summary>
        internal Func<Type> Rules
        {
            get => _rules;
            set
            {
                _rules = value;
                _ask = null;
                _bound = _on = false;
                _next = 0;
            }
        }

        internal bool On(double now)
        {
            if (now < _next) return _on;
            _next = now + Every;
            try
            {
                if (!_bound)
                {
                    _bound = true;
                    var type = _rules();
                    if (type == null) _say("No Cheats Menu here, so there is no \"No knockout\" rule to follow.");
                    else _ask = Bind(type);
                }
                _on = _ask != null && _ask();
            }
            catch (Exception e)
            {
                _ask = null;
                _on = false;
                _say($"The Cheats Menu's \"No knockout\" rule can't be read, so only a refused knockout counts: {e.Message}");
            }
            return _on;
        }

        // Rules.On(Rule.NoKnockout), where both the class and the enum are the other mod's own.
        private static Func<bool> Bind(Type rules)
        {
            const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            var on = rules.GetMethod("On", Static);
            var takes = on?.GetParameters();
            if (takes == null || takes.Length != 1 || !takes[0].ParameterType.IsEnum || on.ReturnType != typeof(bool))
                throw new MissingMethodException(rules.FullName, "On");
            var rule = takes[0].ParameterType;
            var typed = typeof(NoKnockoutRule).GetMethod(nameof(Typed), Static).MakeGenericMethod(rule);
            return (Func<bool>)typed.Invoke(null, new[] { on, Enum.Parse(rule, "NoKnockout") });
        }

        private static Func<bool> Typed<TRule>(MethodInfo on, object value)
        {
            var ask = (Func<TRule, bool>)Delegate.CreateDelegate(typeof(Func<TRule, bool>), on);
            var rule = (TRule)value;
            return () => ask(rule);
        }
    }
}
