using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using VisualAPIOrchestrator.Classes;
using VisualAPIOrchestrator.Classes.Intarface;
using VisualAPIOrchestrator.Enum;

namespace VisualAPIOrchestrator.Model
{
    public class NodeIf : Node
    {
        private ELogic _type = ELogic.Equal;

        /// <summary>
        /// Порядок значений соответствует порядку элементов в Params.Sources.
        /// </summary>
        [Browsable(false)]
        public InputPort<object?> Params { get; init; }

        [Browsable(false)]
        public OutputPort<bool> Result { get; init; }

        [Category("Логика")]
        [DisplayName("Логическая операция")]
        [Description("Операция, применяемая к значениям входного порта Params.")]
        public ELogic Type
        {
            get => _type;
            set => SetProperty(ref _type, value);
        }

        [Browsable(false)]
        public bool Answer { get; private set; }

        [Browsable(false)]
        public override string NameType { get => "If"; }

        public NodeIf()
        {
            Name = "If";
            Description = "Logical operation or comparison";
            Params = new InputPort<object?>("Params");
            Result = new OutputPort<bool>("Result");

            Inputs = Params;
            Outputs = Result;
        }

        public override void Run()
        {
            List<object?> values = Params.Values.ToList();

            if (values.Count == 0)
            {
                throw new InvalidOperationException("Нужен хотя бы один входной параметр.");
            }

            Answer = Type switch
            {
                ELogic.And => RunAnd(values),
                ELogic.Or => RunOr(values),
                ELogic.Xor => RunXor(values),
                ELogic.Not => RunNot(values),
                ELogic.Equal => RunEqual(values),
                ELogic.NotEqual => !RunEqual(values),
                ELogic.Greater => RunComparison(values, ELogic.Greater),
                ELogic.GreaterOrEqual => RunComparison(values, ELogic.GreaterOrEqual),
                ELogic.Less => RunComparison(values, ELogic.Less),
                ELogic.LessOrEqual => RunComparison(values, ELogic.LessOrEqual),
                _ => throw new ArgumentOutOfRangeException(
                    nameof(Type), Type, "Неизвестная логическая операция.")
            };

            Result.Value = Answer;
        }

        private static bool RunAnd(IReadOnlyList<object?> values)
        {
            return GetBooleanValues(values).All(value => value);
        }

        private static bool RunOr(IReadOnlyList<object?> values)
        {
            return GetBooleanValues(values).Any(value => value);
        }

        private static bool RunXor(IReadOnlyList<object?> values)
        {
            bool result = false;

            foreach (bool value in GetBooleanValues(values))
            {
                result ^= value;
            }

            return result;
        }

        private static bool RunNot(IReadOnlyList<object?> values)
        {
            if (values.Count != 1)
            {
                throw new InvalidOperationException(
                    "Операция Not принимает ровно один входной параметр.");
            }

            return !GetBooleanValues(values)[0];
        }

        private static bool RunEqual(IReadOnlyList<object?> values)
        {
            EnsureAtLeastTwoValues(values);

            for (int i = 1; i < values.Count; i++)
            {
                if (!ValueConverter.AreEqual(values[0], values[i]))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool RunComparison(
            IReadOnlyList<object?> values,
            ELogic operation)
        {
            EnsureAtLeastTwoValues(values);

            for (int i = 1; i < values.Count; i++)
            {
                int comparison = ValueConverter.Compare(values[i - 1], values[i]);

                bool matches = operation switch
                {
                    ELogic.Greater => comparison > 0,
                    ELogic.GreaterOrEqual => comparison >= 0,
                    ELogic.Less => comparison < 0,
                    ELogic.LessOrEqual => comparison <= 0,
                    _ => throw new ArgumentOutOfRangeException(
                        nameof(operation), operation, "Неизвестная операция сравнения.")
                };

                if (!matches)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool[] GetBooleanValues(IReadOnlyList<object?> values)
        {
            var result = new bool[values.Count];

            for (int i = 0; i < values.Count; i++)
            {
                try
                {
                    result[i] = ValueConverter.ToBoolean(values[i]);
                }
                catch (InvalidOperationException exception)
                {
                    throw new InvalidOperationException(
                        $"Не удалось преобразовать параметр с индексом {i} в bool.",
                        exception);
                }
            }

            return result;
        }

        private static void EnsureAtLeastTwoValues(IReadOnlyList<object?> values)
        {
            if (values.Count < 2)
            {
                throw new InvalidOperationException(
                    "Для операции сравнения нужно минимум два входных параметра.");
            }
        }
    }
}
