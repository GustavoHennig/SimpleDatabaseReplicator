/**
 * Copyright 2006-2018 Gustavo Augusto Hennig
 * 
 * Licensed under the PolyForm Noncommercial License 1.0.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 * 
 * https://polyformproject.org/licenses/noncommercial/1.0.0/
 * 
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 **/
using System;
using System.Collections;

namespace SimpleDatabaseReplicator
{
    public static class ObjectComparison
    {
        public static bool EquivalentValue(object left, object right)
        {
            if (ReferenceEquals(left, right))
                return true;
            if (left is null or DBNull || right is null or DBNull)
                return left is null or DBNull && right is null or DBNull;
            if (left is Array || right is Array)
                return left is Array a && right is Array b && EquivalentArray(a, b);
            if (left is IEnumerable first && right is IEnumerable second && left is not string && right is not string)
                return EquivalentEnumerable(first, second);

            if (left.GetType() == right.GetType())
                return left.Equals(right);
            if (IsExactNumber(left) && IsExactNumber(right))
                return Convert.ToDecimal(left) == Convert.ToDecimal(right);
            if (left is float or double && right is float or double)
                return Convert.ToDouble(left).Equals(Convert.ToDouble(right));

            return false;
        }

        private static bool IsExactNumber(object value) =>
            value is byte or sbyte or short or ushort or int or uint or long or ulong or decimal;

        private static bool EquivalentArray(Array left, Array right)
        {
            if (left.Rank != right.Rank)
                return false;

            for (var dimension = 0; dimension < left.Rank; dimension++)
            {
                if (left.GetLength(dimension) != right.GetLength(dimension) ||
                    left.GetLowerBound(dimension) != right.GetLowerBound(dimension))
                    return false;
            }

            return EquivalentEnumerable(left, right);
        }

        private static bool EquivalentEnumerable(IEnumerable left, IEnumerable right)
        {
            var leftEnumerator = left.GetEnumerator();
            var rightEnumerator = right.GetEnumerator();
            try
            {
                while (true)
                {
                    var hasLeft = leftEnumerator.MoveNext();
                    var hasRight = rightEnumerator.MoveNext();
                    if (hasLeft != hasRight)
                        return false;
                    if (!hasLeft)
                        return true;
                    if (!EquivalentValue(leftEnumerator.Current, rightEnumerator.Current))
                        return false;
                }
            }
            finally
            {
                (leftEnumerator as IDisposable)?.Dispose();
                (rightEnumerator as IDisposable)?.Dispose();
            }
        }
    }

}
