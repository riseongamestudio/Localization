// RichTextKit
// Copyright © 2019-2020 Topten Software. All Rights Reserved.
//
// Licensed under the Apache License, Version 2.0 (the "License"); you may
// not use this product except in compliance with the License. You may obtain
// a copy of the License at
//
// http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS, WITHOUT
// WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied. See the
// License for the specific language governing permissions and limitations
// under the License.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;

namespace Topten.RichTextKit.Utils
{
    /// <summary>
    /// Represents a slice of an array
    /// </summary>
    /// <typeparam name="T">The array type</typeparam>
    [DebuggerDisplay("Length = {Length}")]
    internal struct Slice<T> : IEnumerable<T>, System.Collections.IEnumerable
    {
        /// <summary>
        /// Constructs a new slice covering the entire passed array.
        /// </summary>
        /// <param name="array"></param>
        internal Slice(T[] array)
            : this(array, 0, array.Length)
        {
        }

        /// <summary>
        /// Constructs a new slice for part of the passed array.
        /// </summary>
        /// <param name="array"></param>
        /// <param name="start"></param>
        /// <param name="length"></param>
        internal Slice(T[] array, int start, int length)
        {
            if (start < 0 || start + length > array.Length)
                throw new ArgumentOutOfRangeException($"Invalid sub-slice range ({start},{length}) with array length of {array.Length}");

            stateArray = array;
            stateStart = start;
            stateLength = length;
        }

        /// <summary>
        /// Gets the length of the array slice.
        /// </summary>
        internal int Length
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                return stateLength;
            }

        }

        /// <summary>
        /// Clears the entire slice content
        /// </summary>
        internal void Clear()
        {
            System.Array.Clear(stateArray, stateStart, stateLength);
        }

        /// <summary>
        /// Fill the slice with a specified value
        /// </summary>
        /// <param name="value"></param>
        internal void Fill(T value)
        {
            for (int i = 0; i < stateLength; i++)
            {
                stateArray[i + stateStart] = value;
            }
        }

        /// <summary>
        /// Copy data from another slice into this one
        /// </summary>
        /// <param name="Source">The source data</param>
        internal void Set(Slice<T> Source)
        {
            if (Source.Length != this.Length)
                throw new ArgumentException("Slices must have the same length");
            Array.Copy(Source.Underlying, Source.Start, Underlying, Start, Source.Length);
        }

        /// <summary>
        /// Gets a reference to an element in the slice
        /// </summary>
        /// <param name="index">The element index</param>
        /// <returns>A reference to the element value.</returns>
        internal ref T this[int index]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                if (index < 0 || index >= stateLength)
                    throw new ArgumentOutOfRangeException(nameof(index));
                return ref stateArray[stateStart + index];
            }
        }

        [DebuggerBrowsable(DebuggerBrowsableState.Never)]
        T[] stateArray;

        [DebuggerBrowsable(DebuggerBrowsableState.Never)]
        int stateStart;

        [DebuggerBrowsable(DebuggerBrowsableState.Never)]
        int stateLength;

        /// <summary>
        /// Creates a sub-slice of this slice
        /// </summary>
        /// <param name="start">The slice start index</param>
        /// <param name="length">The slice length</param>
        /// <returns>A new array slice</returns>
        internal Slice<T> SubSlice(int start, int length)
        {
            return new Slice<T>(stateArray, stateStart + start, length);
        }

        /// <summary>
        /// Creates a subslice of an array slice, from a specified position to the end
        /// </summary>
        /// <param name="start">The slice start index</param>
        /// <returns>A new array slice</returns>
        internal Slice<T> SubSlice(int start)
        {
            return SubSlice(start, Length - start);
        }

        /// <summary>
        /// Gets the slice contents as a new array
        /// </summary>
        /// <returns></returns>
        internal T[] ToArray()
        {
            var array = new T[stateLength];
            System.Array.Copy(stateArray, stateStart, array, 0, stateLength);
            return array;
        }

        /// <summary>
        /// Creates a copy of this slice on a new underlying array
        /// </summary>
        /// <returns>A slice representing the copy</returns>
        internal Slice<T> Copy()
        {
            return new Slice<T>(ToArray());
        }

        /// <summary>
        /// Gets the underlying array
        /// </summary>
        internal T[] Underlying => stateArray;

        /// <summary>
        /// Gets the offset of this slice within the underlying array
        /// </summary>
        internal int Start => stateStart;

        IEnumerator<T> IEnumerable<T>.GetEnumerator()
        {
            return new ArraySliceEnumerator<T>(stateArray, stateStart, stateLength);
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()
        {
            return new ArraySliceEnumerator<T>(stateArray, stateStart, stateLength);
        }

        /// <summary>
        /// Split this slice on a delimiter
        /// </summary>
        /// <param name="delimiter">The delimiter</param>
        /// <returns>An enumeration of slices</returns>
        internal IEnumerable<Slice<T>> Split(T delimiter)
        {
            int start = 0;
            for (int i = 0; i < Length; i++)
            {
                if (this[i].Equals(delimiter))
                {
                    yield return SubSlice(start, i - start);
                    start = i + 1;
                }
            }
            yield return SubSlice(start, Length - start);
        }

        /// <summary>
        /// Find the first index of a specified value
        /// </summary>
        /// <param name="value">The value to search for</param>
        /// <returns>The index of the first occurance, or -1 if not found</returns>
        internal int IndexOf(T value)
        {
            for (int i = 0; i < Length; i++)
            {
                if (this[i].Equals(value))
                {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>
        /// Find the first index of one or more valus
        /// </summary>
        /// <param name="values">The value to search for</param>
        /// <returns>The index of the first occurance, of -1 if not found</returns>
        internal int IndexOfAny(params T[] values)
        {
            for (int i = 0; i < Length; i++)
            {
                if (values.Contains(this[i]))
                    return i;
            }

            return -1;
        }

        /// <summary>
        /// Replace all instances of a value with another
        /// </summary>
        /// <param name="replace">The value to replace</param>
        /// <param name="with">The replacement value</param>
        internal void Replace(T replace, T with)
        {
            for (int i = 0; i < Length; i++)
            {
                if (this[i].Equals(replace))
                    this[i] = with;
            }
        }


        /// <summary>
        /// A shared empty slice of type T
        /// </summary>
        internal static Slice<T> Empty => new Slice<T>();

        /// <summary>
        /// Get the slice as a Span
        /// </summary>
        /// <returns></returns>
        internal Span<T> AsSpan() => new Span<T>(stateArray, stateStart, stateLength);
    }
}