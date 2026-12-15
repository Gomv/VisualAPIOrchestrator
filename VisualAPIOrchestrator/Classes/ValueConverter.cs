using System;
using System.ComponentModel;
using System.Globalization;

namespace VisualAPIOrchestrator.Classes
{
    /// <summary>
    /// Преобразует значения для сравнений и логических операций.
    /// Не изменяет исходные значения и не зависит от узлов или графа.
    /// </summary>
    public static class ValueConverter
    {
        public static bool AreEqual(object? left, object? right)
        {
            if (ReferenceEquals(left, right))
            {
                return true;
            }

            if (left is null || right is null)
            {
                return false;
            }

            // Число можно сравнить с другим числом или числовой строкой.
            if (IsNumber(left) || IsNumber(right))
            {
                return CompareNumbers(left, right) == 0;
            }

            if (TryNormalizePair(left, right, out object normalizedLeft, out object normalizedRight))
            {
                return normalizedLeft.Equals(normalizedRight);
            }

            throw CreateComparisonException(left, right);
        }

        public static int Compare(object? left, object? right)
        {
            if (left is null || right is null)
            {
                throw new InvalidOperationException(
                    "Операции больше/меньше не поддерживают null.");
            }

            if (IsNumber(left) || IsNumber(right))
            {
                return CompareNumbers(left, right);
            }

            if (!TryNormalizePair(left, right, out object normalizedLeft, out object normalizedRight))
            {
                throw CreateComparisonException(left, right);
            }

            if (normalizedLeft is string leftText && normalizedRight is string rightText)
            {
                return string.CompareOrdinal(leftText, rightText);
            }

            if (normalizedLeft is IComparable comparable)
            {
                return comparable.CompareTo(normalizedRight);
            }

            throw new InvalidOperationException(
                $"Тип '{normalizedLeft.GetType().Name}' не поддерживает упорядоченное сравнение.");
        }

        public static bool ToBoolean(object? value)
        {
            if (value is bool boolValue)
            {
                return boolValue;
            }

            if (value is string text && bool.TryParse(text, out bool parsedValue))
            {
                return parsedValue;
            }

            string typeName = value?.GetType().Name ?? "null";

            throw new InvalidOperationException(
                $"Значение типа '{typeName}' должно быть bool или строкой, " +
                "которую можно преобразовать в bool.");
        }

        private static int CompareNumbers(object left, object right)
        {
            if (!TryGetNumericValue(left, out NumericValue leftNumber) ||
                !TryGetNumericValue(right, out NumericValue rightNumber))
            {
                throw CreateComparisonException(left, right);
            }

            return leftNumber.CompareTo(rightNumber);
        }

        private static bool TryNormalizePair(
            object left,
            object right,
            out object normalizedLeft,
            out object normalizedRight)
        {
            if (left.GetType() == right.GetType())
            {
                normalizedLeft = left;
                normalizedRight = right;
                return true;
            }

            // Преобразуем строку к типу второго значения: "10" -> int,
            // "true" -> bool, строка даты -> DateTime и т. п.
            if (left is string leftText &&
                TryConvertFromString(leftText, right.GetType(), out object? convertedLeft) &&
                convertedLeft is not null)
            {
                normalizedLeft = convertedLeft;
                normalizedRight = right;
                return true;
            }

            if (right is string rightText &&
                TryConvertFromString(rightText, left.GetType(), out object? convertedRight) &&
                convertedRight is not null)
            {
                normalizedLeft = left;
                normalizedRight = convertedRight;
                return true;
            }

            normalizedLeft = left;
            normalizedRight = right;
            return false;
        }

        private static bool TryConvertFromString(
            string text,
            Type targetType,
            out object? result)
        {
            try
            {
                TypeConverter converter = TypeDescriptor.GetConverter(targetType);

                if (converter.CanConvertFrom(typeof(string)))
                {
                    result = converter.ConvertFrom(null, CultureInfo.CurrentCulture, text);
                    return result is not null;
                }

                if (typeof(IConvertible).IsAssignableFrom(targetType))
                {
                    result = Convert.ChangeType(text, targetType, CultureInfo.CurrentCulture);
                    return result is not null;
                }
            }
            catch (Exception exception) when (
                exception is FormatException or InvalidCastException or OverflowException
                or ArgumentException or NotSupportedException)
            {
                // Вызывающий код выдаст общую ошибку с типами значений.
            }

            result = null;
            return false;
        }

        private static bool TryGetNumericValue(object value, out NumericValue result)
        {
            if (value is string text)
            {
                return TryParseNumericString(text, out result);
            }

            if (value is double doubleValue)
            {
                result = new NumericValue(doubleValue);
                return true;
            }

            if (value is float floatValue)
            {
                result = new NumericValue(floatValue);
                return true;
            }

            if (IsNumber(value))
            {
                result = new NumericValue(Convert.ToDecimal(value, CultureInfo.InvariantCulture));
                return true;
            }

            result = default;
            return false;
        }

        private static bool TryParseNumericString(string text, out NumericValue result)
        {
            if (decimal.TryParse(
                    text, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal decimalValue) ||
                decimal.TryParse(
                    text, NumberStyles.Any, CultureInfo.CurrentCulture, out decimalValue))
            {
                result = new NumericValue(decimalValue);
                return true;
            }

            if (double.TryParse(
                    text, NumberStyles.Any, CultureInfo.InvariantCulture, out double doubleValue) ||
                double.TryParse(
                    text, NumberStyles.Any, CultureInfo.CurrentCulture, out doubleValue))
            {
                result = new NumericValue(doubleValue);
                return true;
            }

            result = default;
            return false;
        }

        private static bool IsNumber(object value)
        {
            return value is sbyte or byte or short or ushort or int or uint or long or ulong
                or float or double or decimal;
        }

        private static InvalidOperationException CreateComparisonException(
            object left,
            object right)
        {
            return new InvalidOperationException(
                $"Значения типов '{left.GetType().Name}' и '{right.GetType().Name}' " +
                "нельзя сравнить: преобразование невозможно.");
        }

        private readonly struct NumericValue
        {
            private readonly decimal? _decimalValue;
            private readonly double _doubleValue;

            public NumericValue(decimal value)
            {
                _decimalValue = value;
                _doubleValue = 0;
            }

            public NumericValue(double value)
            {
                _decimalValue = null;
                _doubleValue = value;
            }

            public int CompareTo(NumericValue other)
            {
                if (_decimalValue.HasValue && other._decimalValue.HasValue)
                {
                    return _decimalValue.Value.CompareTo(other._decimalValue.Value);
                }

                double left = _decimalValue.HasValue
                    ? (double)_decimalValue.Value
                    : _doubleValue;

                double right = other._decimalValue.HasValue
                    ? (double)other._decimalValue.Value
                    : other._doubleValue;

                return left.CompareTo(right);
            }
        }
    }
}
