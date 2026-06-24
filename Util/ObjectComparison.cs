/**
 * Copyright 2006-2018 Gustavo Augusto Hennig
 * 
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 * 
 * http://www.apache.org/licenses/LICENSE-2.0
 * 
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 **/
using System;
using System.Collections.Generic;
using System.Text;
using SimpleDatabaseReplicator.UI;
using System.Resources;
using System.Globalization;
using System.Threading;
using SimpleDatabaseReplicator.Util;
using System.Collections;

namespace SimpleDatabaseReplicator
{
    public class ObjectComparison
    {
 

        public static bool EquivalentValue(object obj1, object obj2)
        {

            bool ret;

            //const int Fator = 10000;
            if (obj1 is null || obj2 is null) { 
            return (obj1 == obj2);
            }

            if (obj1 is DBNull || obj2 is DBNull)
            {
                return (obj1 == obj2);
            }

            if (obj1 is Array array1 || obj2 is Array)
            {
                return obj1 is Array leftArray &&
                       obj2 is Array rightArray &&
                       EquivalentArray(leftArray, rightArray);
            }

            if (obj1 is IEnumerable enumerable1 && obj1 is not string &&
                obj2 is IEnumerable enumerable2 && obj2 is not string)
            {
                return EquivalentEnumerable(enumerable1, enumerable2);
            }

            switch (obj1.GetType().Name)
            {
                case "Int32":
                case "Int16":
                case "Int64":
                case "Byte":
                case "Decimal":
                case "Float":
                case "Double":
                    ret = (Math.Round(Convert.ToDouble(obj1), 8) == Math.Round(Convert.ToDouble(obj2), 8));
                    break;
                case "DateTime":
                    //Truncate in seconds
                    DateTime dt1 = (DateTime)obj1;
                    DateTime dt2 = (DateTime)obj2;
                    if (dt1 <= Settings.Default.MinDateTime && dt2 <= Settings.Default.MinDateTime)
                        ret = true;
                    else
                        ret = Math.Floor((double)dt1.Ticks / 10000000) == Math.Floor((double)dt2.Ticks / 10000000);
                    break;
                default:
                    ret = true;
                    if (!obj1.Equals(obj2))
                    {
                        if (obj1 != obj2)
                        {
                            ret = false;
                        }
                    }
                    break;
            }
            return ret;
        }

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
