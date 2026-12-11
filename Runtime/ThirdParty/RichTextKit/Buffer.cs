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
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Topten.RichTextKit.Utils
{
    /// <summary>
    /// A growable array of elements of type `T`
    /// </summary>
    /// <typeparam name="T">The buffer element type</typeparam>
    [DebuggerDisplay("Length = {Length}")]
    internal class Buffer<T> : IEnumerable<T>, IEnumerable
    {
        /// <summary>
        /// Constructs a new buffer.
        /// </summary>
        internal Buffer()
        {
            // Create initial array
            stateData = new T[32];
        }

        /// <summary>
        /// The data held by this buffer
        /// </summary>
        T[] stateData;

        /// <summary>
        /// The data held by this buffer
        /// </summary>
        internal T[] Underlying => stateData;

        /// <summary>
        /// The used length of the buffer
        /// </summary>
        [DebuggerBrowsable(DebuggerBrowsableState.Never)]
        int stateLength;

        /// <summary>
        /// Gets or sets the length of the buffer
        /// </summary>
        /// <remarks>
        /// The internal buffer will be grown if the new length is larger
        /// than the current buffer size.
        /// </remarks>
        internal int Length
        {
            get => stateLength;
            set
            {
                // Now grow buffer
                if (!GrowBuffer(value))
                {
                    // If the length is increasing, but we didn't re-size the buffer
                    // then we need to clear the new elements.
                    if (value > stateLength)
                    {
                        Array.Clear(stateData, stateLength, value - stateLength);
                    }
                }

                // Store new length
                stateLength = value;
            }
        }

        /// <summary>
        /// Ensures the buffer has sufficient capacity
        /// </summary>
        /// <param name="requiredLength"></param>
        /// <returns></returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        bool GrowBuffer(int requiredLength)
        {
            if (requiredLength <= stateData.Length)
                return false;

            // Work out new length
            int newLength;
            if (stateData.Length < 1048576)
            {
                // Below 1MB, grow by doubling...
                newLength = stateData.Length * 2;
            }
            else
            {
                // otherwise grow by 1mb at a time...
                newLength = stateData.Length + 1048576;
            }

            // Make sure we're allocating enough
            if (newLength < requiredLength)
                newLength = requiredLength;

            // Allocate new buffer, only copying stateLength, not Data.Length
            var newData = new T[newLength];
            Array.Copy(stateData, 0, newData, 0, stateLength);
            stateData = newData;

            return true;
        }

        /// <summary>
        /// Clears the buffer, keeping the internally allocated array.
        /// </summary>
        internal void Clear()
        {
            stateLength = 0;
        }

        /// <summary>
        /// Inserts room into the buffer
        /// </summary>
        /// <param name="position">The position to insert at</param>
        /// <param name="length">The length to insert</param>
        /// <param name="clear">Whether to clear the inserted part of the buffer</param>
        /// <returns>The new buffer area as a slice</returns>
        internal Slice<T> Insert(int position, int length, bool clear = true)
        {
            // Grow internal buffer?
            GrowBuffer(stateLength + length);

            // Shuffle existing to make room for inserted data
            if (position < stateLength)
            {
                Array.Copy(stateData, position, stateData, position + length, stateLength - position);
            }

            // Update the length
            stateLength += length;

            // Clear it?
            if (clear)
                Array.Clear(stateData, position, length);

            // Return slice
            return SubSlice(position, length);
        }

        /// <summary>
        /// Insert a slice of data into this buffer
        /// </summary>
        /// <param name="position">The position to insert at</param>
        /// <param name="data">The data to insert</param>
        /// <returns>The newly inserted data as a slice</returns>
        internal Slice<T> Insert(int position, Slice<T> data)
        {
            // Make room
            var slice = Insert(position, data.Length, false);

            // Copy in the source slice
            Array.Copy(data.Underlying, data.Start, stateData, position, data.Length);

            // Return slice
            return slice;
        }

        /// <summary>
        /// Adds to the buffer, returning a slice of requested size
        /// </summary>
        /// <param name="length">Number of elements to add</param>
        /// <param name="clear">True to clear the content; otherwise false</param>
        /// <returns>A slice representing the allocated elements.</returns>
        internal Slice<T> Add(int length, bool clear = true)
        {
            return Insert(stateLength, length, clear);
        }

        /// <summary>
        /// Add a slice of data to this buffer.
        /// </summary>
        /// <param name="slice">The slice to be added</param>
        /// <returns>A slice representing the added elements.</returns>
        internal Slice<T> Add(Slice<T> slice)
        {
            var pos = stateLength;

            // Grow internal buffer?
            GrowBuffer(stateLength + slice.Length);
            stateLength += slice.Length;

            // Copy in the slice
            Array.Copy(slice.Underlying, slice.Start, stateData, pos, slice.Length);

            // Return position
            return SubSlice(pos, slice.Length);
        }

        /// <summary>
        /// Delete a section of the buffer
        /// </summary>
        /// <param name="from">The position to delete from</param>
        /// <param name="length">The length to of the deletion</param>
        internal void Delete(int from, int length)
        {
            // Clamp to buffer size
            if (from >= stateLength)
                return;
            if (from + length >= stateLength)
                length = stateLength - from;

            // Shuffle trailing data
            if (from + length < stateLength)
            {
                Array.Copy(stateData, from + length, stateData, from, stateLength - (from + length));
            }

            // Update length
            stateLength -= length;
        }

        /// <summary>
        /// Gets a reference to an element in the buffer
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
                return ref stateData[index];
            }
        }

        /// <summary>
        /// Returns a range within this buffer as a <see cref="Slice{T}"/>
        /// </summary>
        /// <param name="start">Start offset of the slice</param>
        /// <param name="length">Length of the slice</param>
        /// <returns>A slice for the specified sub-range</returns>
        internal Slice<T> SubSlice(int start, int length)
        {
            if (start < 0 || start + length > stateLength)
            {
                throw new ArgumentOutOfRangeException($"Invalid buffer slice range ({start},{length}) with buffer length of {stateLength}");
            }

            return new Slice<T>(stateData, start, length);
        }

        /// <summary>
        /// Returns the entire buffer contents as a <see cref="Slice{T}"/>
        /// </summary>
        /// <returns>A Slice</returns>
        internal Slice<T> AsSlice()
        {
            return SubSlice(0, stateLength);
        }

        /// <summary>
        /// Split the utf32 buffer on a codepoint type
        /// </summary>
        /// <param name="delim">The delimiter</param>
        /// <returns>An enumeration of slices</returns>
        internal IEnumerable<Slice<T>> Split(T delim)
        {
            int start = 0;
            for (int i = 0; i < Length; i++)
            {
                if (stateData[i].Equals(delim))
                {
                    yield return SubSlice(start, i - start);
                    start = i + 1;
                }
            }
            yield return SubSlice(start, Length - start);
        }

        /// <summary>
        /// Split the utf32 buffer on a codepoint type
        /// </summary>
        /// <param name="delim">The delimiter to split on</param>
        /// <returns>An enumeration of offset/length for each range</returns>
        internal IEnumerable<(int Offset, int Length)> GetRanges(T delim)
        {
            int start = 0;
            for (int i = 0; i < Length; i++)
            {
                if (stateData[i].Equals(delim))
                {
                    yield return (start, i - start);
                    start = i + 1;
                }
            }
            yield return (start, Length - start);
        }

        /// <summary>
        /// Replaces all instances of a value in the buffer with another value
        /// </summary>
        /// <param name="oldValue">The value to replace</param>
        /// <param name="newValue">The new value</param>
        /// <returns>The number of replacements made</returns>
        internal int Replace(T oldValue, T newValue)
        {
            int count = 0;
            for (int i = 0; i < Length; i++)
            {
                if (stateData[i].Equals(oldValue))
                {
                    stateData[i] = newValue;
                    count++;
                }
            }
            return count;
        }

        IEnumerator<T> IEnumerable<T>.GetEnumerator()
        {
            return new ArraySliceEnumerator<T>(stateData, 0, stateLength);
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return new ArraySliceEnumerator<T>(stateData, 0, stateLength);
        }
    }
}