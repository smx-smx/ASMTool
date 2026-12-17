#region License
/*
 * Copyright (C) 2019 Stefano Moioli <smxdev4@gmail.com>
 * This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at http://mozilla.org/MPL/2.0/.
 */
#endregion
﻿using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace AsmTool
{
	public class AsmMemory : IDisposable
	{
		private readonly UInt32 handle;
		private readonly uint size;
		private bool disposed;

		private readonly IAsmIO io;

		public AsmMemory(IAsmIO io, uint address, uint size) {
			this.io = io;

			this.size = size;
			this.handle = io.MapAsmIO(address, size);
			if (this.handle == 0) {
				throw new InvalidOperationException($"Failed to map IO memory at 0x{address:X8} (size 0x{size:X})");
			}
		}

		public unsafe byte[] Read(uint offset, uint size) {
			if (disposed) {
				throw new ObjectDisposedException(nameof(AsmMemory));
			}
			byte[] buf = new byte[(int)size];
			fixed(byte *bufPtr = buf) {
				// asmedia reads 1 byte at a time, replicate for safety
				for (uint i = 0; i < size; i++) {
					Read(bufPtr + i, offset + i, 1);
				}
			}
			return buf;
		}

		private unsafe void Read(byte *ptr, uint offset, uint size) {
			io.ReadMEM(handle + offset, size, new IntPtr(ptr));
		}

		public void Dispose() {
			if (disposed) {
				return;
			}
			disposed = true;
			io.UnmapAsmIO(handle, size);
		}
	}
}
