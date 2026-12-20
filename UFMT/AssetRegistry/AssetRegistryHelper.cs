#pragma warning disable
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UAssetAPI;
using UAssetAPI.PropertyTypes.Objects;


namespace UFMT
{
    namespace Helper
    {
        public class FString
        {
            public string Value { get; set; }
            public Encoding Encoding { get; set; }

            public FString() { }
            public FString(string value, Encoding encoding = null)
            {
                if (encoding == null) encoding = Encoding.UTF8.GetByteCount(value) == value.Length ? Encoding.ASCII : Encoding.Unicode;
                Value = value;
                Encoding = encoding;
            }
        }
        public class FName
        {
            public FString Value { get; set; }
            public int Number { get; set; }

            public FName() { }
            public FName(string value, int number = 0)
            {
                Value = value == null ? new FString(null) : new FString(value);
                Number = number;
            }
        }
        public class AssetRegistry
        {
            public byte[] Header { get; set; }
            public uint Unknown { get; set; }
            public List<FAssetData> fAssetDatas { get; set; } = new List<FAssetData>();
            public Dictionary<FString, uint> keyValuePairs { get; set; } = new Dictionary<FString, uint>();

            public class FAssetData
            {
                public FName ObjectPath { get; set; }
                public FName PackagePath { get; set; }
                public FName AssetClass { get; set; }
                public FName PackageName { get; set; }
                public FName AssetName { get; set; }
                public List<Tuple<FString, FString>> TagAndValue { get; set; } = new List<Tuple<FString, FString>>();
                public List<uint> ChunkIDs { get; set; } = new List<uint>();
                public uint PackageTags { get; set; }

            }

            public void Read(byte[] infile)
            {
                MemoryStream ms = new MemoryStream(infile);
                BinaryStream bs = new BinaryStream(ms);

                List<FString> StringTable = new List<FString>();

                Header = bs.ReadBytes(16);
                Unknown = bs.ReadUInt32();
                long StringOffset = bs.ReadInt64();
                uint EntryCount = bs.ReadUInt32();

                bs.Seek(StringOffset, SeekOrigin.Begin);
                uint stringcount = bs.ReadUInt32();

                for (uint i = 0; i < stringcount; i++)
                {
                    FString fstring = new FString();
                    int stringSize = bs.ReadInt32();
                    if (stringSize > 0)
                    {
                        fstring.Value = Encoding.ASCII.GetString(bs.ReadBytes(stringSize)).Replace("\0", "");
                        fstring.Encoding = Encoding.ASCII;
                        uint hash = bs.ReadUInt32();
                    }
                    else
                    {
                        fstring.Value = Encoding.Unicode.GetString(bs.ReadBytes((stringSize * -1) * 2)).Replace("\0", "");
                        fstring.Encoding = Encoding.Unicode;
                        uint hash = bs.ReadUInt32();
                    }
                    StringTable.Add(fstring);
                    keyValuePairs.Add(fstring, i);
                }

                bs.Seek(0x20, SeekOrigin.Begin);
                for (uint i = 0; i < EntryCount; i++)
                {
                    FAssetData fAssetData = new FAssetData();
                    fAssetData.ObjectPath = new FName() { Value = StringTable[(int)bs.ReadUInt32()], Number = bs.ReadInt32() };
                    fAssetData.PackagePath = new FName() { Value = StringTable[(int)bs.ReadUInt32()], Number = bs.ReadInt32() };
                    fAssetData.AssetClass = new FName() { Value = StringTable[(int)bs.ReadUInt32()], Number = bs.ReadInt32() };
                    fAssetData.PackageName = new FName() { Value = StringTable[(int)bs.ReadUInt32()], Number = bs.ReadInt32() };
                    fAssetData.AssetName = new FName() { Value = StringTable[(int)bs.ReadUInt32()], Number = bs.ReadInt32() };

                    uint mapSize = bs.ReadUInt32();
                    for (uint y = 0; y < mapSize; y++)
                    {
                        FString Tag = StringTable[(int)bs.ReadUInt64()];
                        FString Value = new FString();
                        int stringSize = bs.ReadInt32();
                        if (stringSize > 0)
                        {
                            Value.Value = Encoding.ASCII.GetString(bs.ReadBytes(stringSize)).Replace("\0", "");
                            Value.Encoding = Encoding.ASCII;
                        }
                        else
                        {
                            Value.Value = Encoding.Unicode.GetString(bs.ReadBytes((stringSize * -1) * 2)).Replace("\0", "");
                            Value.Encoding = Encoding.Unicode;
                        }
                        fAssetData.TagAndValue.Add(new Tuple<FString, FString>(Tag, Value));
                    }

                    uint chunkIDCount = bs.ReadUInt32();
                    for (uint y = 0; y < chunkIDCount; y++)
                    {
                        fAssetData.ChunkIDs.Add(bs.ReadUInt32());
                    }
                    fAssetData.PackageTags = bs.ReadUInt32();
                    fAssetDatas.Add(fAssetData);
                }
                bs.Close();
                ms.Close();
            }

            public byte[] Make()
            {
                MemoryStream ms = new MemoryStream();
                BinaryStream bs = new BinaryStream(ms);

                bs.Write(Header);
                bs.Write(Unknown);
                bs.Write((long)0);
                bs.Write((uint)fAssetDatas.Count);

                foreach (var fassdata in fAssetDatas)
                {
                    bs.Write(GetKey(fassdata.ObjectPath.Value));
                    bs.Write(fassdata.ObjectPath.Number);
                    bs.Write(GetKey(fassdata.PackagePath.Value));
                    bs.Write(fassdata.PackagePath.Number);
                    bs.Write(GetKey(fassdata.AssetClass.Value));
                    bs.Write(fassdata.AssetClass.Number);
                    bs.Write(GetKey(fassdata.PackageName.Value));
                    bs.Write(fassdata.PackageName.Number);
                    bs.Write(GetKey(fassdata.AssetName.Value));
                    bs.Write(fassdata.AssetName.Number);

                    bs.Write((uint)fassdata.TagAndValue.Count);
                    foreach (var tagvalue in fassdata.TagAndValue)
                    {
                        bs.Write((long)GetKey(tagvalue.Item1));
                        if (tagvalue.Item2.Encoding == Encoding.ASCII)
                        {
                            bs.Write((int)tagvalue.Item2.Value.Length + 1);
                            bs.Write(Encoding.ASCII.GetBytes(tagvalue.Item2.Value));
                            bs.Write((byte)0x0);
                        }
                        else
                        {
                            bs.Write((int)(tagvalue.Item2.Value.Length + 1) * -1);
                            bs.Write(Encoding.Unicode.GetBytes(tagvalue.Item2.Value));
                            bs.Write((short)0x0);
                        }
                    }

                    bs.Write((uint)fassdata.ChunkIDs.Count);
                    foreach (var ChunkID in fassdata.ChunkIDs)
                    {
                        bs.Write((uint)ChunkID);
                    }
                    bs.Write((uint)fassdata.PackageTags);
                }

                bs.Write((long)0);

                long stringTablePOS = bs.Tell();
                bs.Write(keyValuePairs.Values.Count);
                foreach (var fstring in keyValuePairs.Keys)
                {
                    if (fstring.Encoding == Encoding.ASCII)
                    {
                        bs.Write((int)fstring.Value.Length + 1);
                        bs.Write(Encoding.ASCII.GetBytes(fstring.Value));
                        bs.Write((byte)0x0);
                        bs.Write(CRCGenerator.GenerateHash(new UAssetAPI.UnrealTypes.FString(fstring.Value), false));
                    }
                    else
                    {
                        bs.Write((int)(fstring.Value.Length + 1) * -1);
                        bs.Write(Encoding.Unicode.GetBytes(fstring.Value));
                        bs.Write((short)0x0);
                        bs.Write(CRCGenerator.GenerateHash(new UAssetAPI.UnrealTypes.FString(fstring.Value), false));
                    }
                }

                bs.Seek(0x14, SeekOrigin.Begin);
                bs.Write(stringTablePOS);

                byte[] file = ms.ToArray();
                bs.Close();
                ms.Close();
                return file;
            }

            private uint GetKey(FString fString)
            {
                uint value;
                try
                {
                    value = keyValuePairs[fString];
                }
                catch (KeyNotFoundException e)
                {
                    keyValuePairs.Add(fString, (uint)keyValuePairs.Count);
                    value = keyValuePairs[fString];
                }
                return value;
            }
        }
        public sealed class BinaryStream : IDisposable
        {
            private const int _bufferLength = 8;
            private const int _dynaBufferLength = 4096;
            private readonly bool _leaveOpen;

                        public bool IsLittleEndian;

            private byte[] _buffer = new byte[_bufferLength];
            private Decoder _cDecoderV;
            private Encoding _cEncoding;
            private Stream _stream;

                        public BinaryStream(Stream stream, bool littleEndian = true, bool leaveOpen = false)
                : this(stream, Encoding.Unicode, littleEndian, leaveOpen)
            {
            }

                        public BinaryStream(Stream stream, Encoding encoding, bool littleEndian = true, bool leaveOpen = false)
            {
                if (stream == null)
                {
                    throw new ArgumentNullException("stream");
                }
                if (encoding == null)
                {
                    throw new ArgumentNullException("encoding");
                }
                if (!stream.CanRead && !stream.CanWrite)
                {
                    throw new ArgumentException("Cannot read or write from stream.", "stream");
                }
                _stream = stream;
                _cEncoding = encoding;
                IsLittleEndian = littleEndian;
                _leaveOpen = leaveOpen;
            }

            private Decoder _cDecoder
            {
                get
                {
                    if (_cDecoderV == null)
                    {
                        _cDecoderV = _cEncoding.GetDecoder();
                    }
                    return _cDecoderV;
                }
            }

                        public Encoding TextEncoding
            {
                get { return _cEncoding; }
                set
                {
                    if (value == null)
                    {
                        throw new ArgumentNullException();
                    }
                    _cEncoding = value;
                    _cDecoderV = null;
                }
            }

                        public Stream BaseStream
            {
                get
                {
                    if (_stream.CanWrite)
                    {
                        _stream.Flush();
                    }
                    return _stream;
                }
            }

                        public bool IsOpen
            {
                get { return _stream != null; }
            }

                        public bool CanRead
            {
                get { return _stream != null ? _stream.CanRead : false; }
            }

                        public bool CanWrite
            {
                get { return _stream != null ? _stream.CanWrite : false; }
            }

                        public void Dispose()
            {
                if (_stream != null)
                {
                    if (!_leaveOpen)
                    {
                        _stream.Close();
                    }
                    _stream = null;
                }
                _buffer = null;
            }

                        public void Close()
            {
                Dispose();
            }

            private void SwapBufferBytes(int length)
            {
                for (int off = 0, t = length / 2; off < t; ++off)
                {
                    byte b = _buffer[off];
                    _buffer[off] = _buffer[length - off - 1];
                    _buffer[length - off - 1] = b;
                }
            }

                        public long Seek(long offset, SeekOrigin origin)
            {
                return _stream.Seek(offset, origin);
            }

                        public long Tell()
            {
                return _stream.Position;
            }
                        public long ChangePosition(int newpos)
            {
                _stream.Position = newpos;
                return _stream.Position;
            }

            #region Reading functions

            private void FillBuffer(int count)
            {
                if (_stream == null)
                {
                    throw new ObjectDisposedException(GetType().FullName);
                }
                if (!_stream.CanRead)
                {
                    throw new NotSupportedException();
                }
                if (count < 0 || count > _bufferLength)
                {
                    throw new ArgumentOutOfRangeException("count");
                }
                int t;
                if (count == 1)
                {
                    t = _stream.ReadByte();
                    if (t == -1)
                    {
                        throw new EndOfStreamException();
                    }
                    _buffer[0] = (byte)t;
                }
                else if (count != 0)
                {
                    int off = 0;
                    do
                    {
                        t = _stream.Read(_buffer, off, count - off);
                        if (t == 0)
                        {
                            throw new EndOfStreamException();
                        }
                        off += t;
                    } while (off < count);
                    if (!IsLittleEndian)
                    {
                        SwapBufferBytes(count);
                    }
                }
            }

            private int IntReadChars(char[] buffer, int index, int count, Encoding encode, Decoder decoder)
            {
                int cpS = 1;
                if (encode is UnicodeEncoding)
                {
                    cpS = 2;
                }
                else if (encode is UTF32Encoding)
                {
                    cpS = 4;
                }
                int rem = count;
                while (rem > 0)
                {
                    int read = Math.Min(rem * cpS, _bufferLength);
                    read = _stream.Read(_buffer, 0, read);
                    if (read == 0)
                    {
                        return count - rem;
                    }
                    read = decoder.GetChars(_buffer, 0, read, buffer, index);
                    rem -= read;
                    index += read;
                }
                return count;
            }

                        public int Read(byte[] buffer, int index, int count)
            {
                if (_stream == null)
                {
                    throw new ObjectDisposedException(GetType().FullName);
                }
                if (!_stream.CanRead)
                {
                    throw new NotSupportedException();
                }
                return _stream.Read(buffer, index, count);
            }

                        public bool ReadBoolean()
            {
                FillBuffer(1);
                return _buffer[0] != 0;
            }

                        public byte ReadByte()
            {
                FillBuffer(1);
                return _buffer[0];
            }

                        public byte[] ReadBytes(int count)
            {
                if (count < 0)
                {
                    throw new ArgumentOutOfRangeException("count");
                }
                if (_stream == null)
                {
                    throw new ObjectDisposedException(GetType().FullName);
                }
                if (!_stream.CanRead)
                {
                    throw new NotSupportedException();
                }
                if (count == 0)
                {
                    return new byte[0];
                }
                var buffer = new byte[count];
                int off = 0;
                do
                {
                    int t = _stream.Read(buffer, off, count);
                    if (t == 0)
                    {
                        break;
                    }
                    off += t;
                    count -= t;
                } while (count > 0);
                if (off != count)
                {
                    Array.Resize(ref buffer, off);
                }
                return buffer;
            }

                        public char[] ReadChars(int count)
            {
                if (_stream == null)
                {
                    throw new ObjectDisposedException(GetType().FullName);
                }
                if (!_stream.CanRead)
                {
                    throw new NotSupportedException();
                }
                if (count < 0)
                {
                    throw new ArgumentOutOfRangeException("count");
                }
                var buffer = new char[count];
                int read = IntReadChars(buffer, 0, count, _cEncoding, _cDecoder);
                if (read != count)
                {
                    Array.Resize(ref buffer, read);
                }
                return buffer;
            }

                        public string ReadCString()
            {
                if (_stream == null)
                {
                    throw new ObjectDisposedException(GetType().FullName);
                }
                if (!_stream.CanRead)
                {
                    throw new NotSupportedException();
                }
                var s = new StringBuilder();
                Encoding encoding = _cEncoding;
                Decoder decoder = _cDecoder;
                var buffer = new char[1];
                do
                {

                    if (buffer[0] == '\0')
                    {
                        break;
                    }
                    s.Append(buffer[0]);
                } while (true);
                return s.ToString();
            }

                        public string ReadShiftJISString()
            {
                if (_stream == null)
                {
                    throw new ObjectDisposedException(GetType().FullName);
                }
                if (!_stream.CanRead)
                {
                    throw new NotSupportedException();
                }
                var s = new StringBuilder();
                Encoding encoding = _cEncoding;
                byte[] buffer = new byte[1];
                do
                {
                    FillBuffer(1);
                    if (_buffer[0] == 0x0)
                    {
                        break;
                    }
                    buffer[0] = _buffer[0];
                    s.Append(Encoding.GetEncoding(932).GetString(buffer));
                } while (true);
                return s.ToString();
            }

            public string ReadString(int length = -1)
            {
                if (_stream == null)
                {
                    throw new ObjectDisposedException(GetType().FullName);
                }
                if (!_stream.CanRead)
                {
                    throw new NotSupportedException();
                }
                var s = new StringBuilder();
                Encoding encoding = _cEncoding;
                byte[] buffer = new byte[1];
                do
                {
                    if (length > 0 && s.Length < length)
                    {
                        FillBuffer(1);
                        if (_buffer[0] == 0x0)
                        {
                            break;
                        }
                        buffer[0] = _buffer[0];
                        s.Append(Encoding.UTF8.GetString(buffer));
                    }
                    else
                    {
                        break;
                    }
                } while (true);
                return s.ToString();
            }

            public float ReadFloat()
            {
                FillBuffer(4);
                byte[] buffer = new byte[] { _buffer[0], _buffer[1], _buffer[2], _buffer[3] };

                return BitConverter.ToSingle(buffer, 0);
            }

            public Guid ReadGUID()
            {
                string sbuffer = "{";
                FillBuffer(4);
                sbuffer = sbuffer + BitConverter.ToString(_buffer.Reverse().ToArray()) + "-";
                FillBuffer(2);
                sbuffer = sbuffer + BitConverter.ToString(_buffer.Reverse().ToArray()) + "-";
                FillBuffer(2);
                sbuffer = sbuffer + BitConverter.ToString(_buffer.Reverse().ToArray()) + "-";
                FillBuffer(2);
                sbuffer = sbuffer + BitConverter.ToString(_buffer.Reverse().ToArray()) + "-";
                FillBuffer(6);
                sbuffer = sbuffer + BitConverter.ToString(_buffer.Reverse().ToArray()) + "}";
                return new Guid(sbuffer);
            }

                        public ushort ReadUInt16()
            {
                FillBuffer(2);
                return (ushort)(_buffer[0] | (_buffer[1] << 8));
            }

                        public uint ReadUInt32()
            {
                FillBuffer(4);
                return (uint)(_buffer[0] | (_buffer[1] << 8) | (_buffer[2] << 16) | (_buffer[3] << 24));
            }

                        public ulong ReadUInt64()
            {
                FillBuffer(8);
                return _buffer[0] | ((ulong)_buffer[1] << 8) | ((ulong)_buffer[2] << 16) | ((ulong)_buffer[3] << 24) |
                       ((ulong)_buffer[4] << 32) | ((ulong)_buffer[5] << 40) | ((ulong)_buffer[6] << 48) |
                       ((ulong)_buffer[7] << 56);
            }

            public short ReadInt16()
            {
                return unchecked((short)ReadUInt16());
            }

            public int ReadInt32()
            {
                return unchecked((int)ReadUInt32());
            }

            public long ReadInt64()
            {
                return unchecked((long)ReadUInt64());
            }

                        public void CopyTo(Stream v)
            {
                if (_stream == null)
                {
                    throw new ObjectDisposedException(GetType().FullName);
                }
                if (v == null)
                {
                    throw new ArgumentNullException("v");
                }
                if (!_stream.CanRead || !v.CanWrite)
                {
                    throw new NotSupportedException();
                }
                int num;
                var buffer = new byte[_dynaBufferLength];
                while ((num = v.Read(buffer, 0, _dynaBufferLength)) != 0)
                {
                    _stream.Write(buffer, 0, num);
                }
            }

            #endregion Reading functions

            #region Writing functions

                        public void Flush()
            {
                if (_stream == null)
                {
                    throw new ObjectDisposedException(GetType().FullName);
                }
                _stream.Flush();
            }

                        public void Write(char[] v)
            {
                if (_stream == null)
                {
                    throw new ObjectDisposedException(GetType().FullName);
                }
                if (!_stream.CanWrite)
                {
                    throw new NotSupportedException();
                }
                byte[] buffer = _cEncoding.GetBytes(v, 0, v.Length);
                _stream.Write(buffer, 0, buffer.Length);
            }

            public void Write(string v)
            {
                if (_stream == null)
                {
                    throw new ObjectDisposedException(GetType().FullName);
                }
                if (!_stream.CanWrite)
                {
                    throw new NotSupportedException();
                }
                byte[] buffer = Encoding.UTF8.GetBytes(v);
                _stream.Write(buffer, 0, buffer.Length);
            }

            public void WriteWideString(string v)
            {
                if (_stream == null)
                {
                    throw new ObjectDisposedException(GetType().FullName);
                }
                if (!_stream.CanWrite)
                {
                    throw new NotSupportedException();
                }
                byte[] buffer = Encoding.UTF8.GetBytes(v);
                byte[] buffer2 = new byte[buffer.Length * 2];
                for (int i = 0; i < buffer.Length; i++)
                {
                    buffer2[i * 2] = (byte)buffer[i];
                }
                _stream.Write(buffer2, 0, buffer.Length * 2);
            }

                        public void Write(byte[] buffer, int index, int count)
            {
                if (_stream == null)
                {
                    throw new ObjectDisposedException(GetType().FullName);
                }
                if (!_stream.CanWrite)
                {
                    throw new NotSupportedException();
                }
                if (buffer == null)
                {
                    throw new ArgumentNullException("buffer");
                }
                if (index < 0)
                {
                    throw new ArgumentOutOfRangeException("index");
                }
                if (count < 0)
                {
                    throw new ArgumentOutOfRangeException("count");
                }
                if (buffer.Length - index < count)
                {
                    throw new ArgumentException();
                }
                _stream.Write(buffer, index, count);
            }

                        public void Write(bool v)
            {
                if (_stream == null)
                {
                    throw new ObjectDisposedException(GetType().FullName);
                }
                if (!_stream.CanWrite)
                {
                    throw new NotSupportedException();
                }
                _stream.WriteByte(v ? (byte)1 : (byte)0);
            }

                        public void Write(byte v)
            {
                if (_stream == null)
                {
                    throw new ObjectDisposedException(GetType().FullName);
                }
                if (!_stream.CanWrite)
                {
                    throw new NotSupportedException();
                }
                _stream.WriteByte(v);
            }

                        public void Write(byte[] buffer)
            {
                if (_stream == null)
                {
                    throw new ObjectDisposedException(GetType().FullName);
                }
                if (!_stream.CanWrite)
                {
                    throw new NotSupportedException();
                }
                if (buffer == null)
                {
                    throw new ArgumentNullException("buffer");
                }
                _stream.Write(buffer, 0, buffer.Length);
            }

                        public void Write(ushort v)
            {
                if (_stream == null)
                {
                    throw new ObjectDisposedException(GetType().FullName);
                }
                if (!_stream.CanWrite)
                {
                    throw new NotSupportedException();
                }
                _buffer[0] = (byte)v;
                _buffer[1] = (byte)(v >> 8);
                if (!IsLittleEndian)
                {
                    SwapBufferBytes(2);
                }
                _stream.Write(_buffer, 0, 2);
            }

                        public void Write(uint v)
            {
                if (_stream == null)
                {
                    throw new ObjectDisposedException(GetType().FullName);
                }
                if (!_stream.CanWrite)
                {
                    throw new NotSupportedException();
                }
                _buffer[0] = (byte)v;
                _buffer[1] = (byte)(v >> 8);
                _buffer[2] = (byte)(v >> 16);
                _buffer[3] = (byte)(v >> 24);
                if (!IsLittleEndian)
                {
                    SwapBufferBytes(4);
                }
                _stream.Write(_buffer, 0, 4);
            }

                        public void Write(ulong v)
            {
                if (_stream == null)
                {
                    throw new ObjectDisposedException(GetType().FullName);
                }
                if (!_stream.CanWrite)
                {
                    throw new NotSupportedException();
                }
                _buffer[0] = (byte)v;
                _buffer[1] = (byte)(v >> 8);
                _buffer[2] = (byte)(v >> 16);
                _buffer[3] = (byte)(v >> 24);
                _buffer[4] = (byte)(v >> 32);
                _buffer[5] = (byte)(v >> 40);
                _buffer[6] = (byte)(v >> 48);
                _buffer[7] = (byte)(v >> 56);
                if (!IsLittleEndian)
                {
                    SwapBufferBytes(8);
                }
                _stream.Write(_buffer, 0, 8);
            }

            public void Write(short v)
            {
                Write(unchecked((ushort)v));
            }

            public void Write(int v)
            {
                Write(unchecked((uint)v));
            }

            public void Write(long v)
            {
                Write(unchecked((ulong)v));
            }

                        public void Write(Stream v)
            {
                if (_stream == null)
                {
                    throw new ObjectDisposedException(GetType().FullName);
                }
                if (v == null)
                {
                    throw new ArgumentNullException("v");
                }
                if (!_stream.CanWrite || !v.CanRead)
                {
                    throw new NotSupportedException();
                }
                int num;
                var buffer = new byte[_dynaBufferLength];
                while ((num = v.Read(buffer, 0, _dynaBufferLength)) != 0)
                {
                    _stream.Write(buffer, 0, num);
                }
            }

            #endregion Writing functions
        }
        public static class AssetRegistryHelper
        {
            public static void Inject(byte[] assetRegistryInBytes, string[] files, string outputPath)
            {
                AssetRegistry assetRegistry = new AssetRegistry();
                assetRegistry.Read(assetRegistryInBytes);

                foreach (string file in files)
                {
                    try
                    {
                        JObject json = JObject.Parse(file);

                        var fAssetData = new AssetRegistry.FAssetData
                        {
                            ObjectPath = new FName(json["ObjectPath"]?.ToString()),
                            PackagePath = new FName(json["PackagePath"]?.ToString()),
                            AssetClass = new FName(json["AssetClass"]?.ToString()),
                            PackageName = new FName(json["PackageName"]?.ToString()),
                            AssetName = new FName(json["AssetName"]?.ToString()),
                            PackageTags = json["PackageTags"]?.Value<uint>() ?? 0,
                        };

                        if (json["ChunkIDs"] is JArray chunkArray)
                        {
                            fAssetData.ChunkIDs = chunkArray.Select(c => c.Value<uint>()).ToList();
                        }

                        if (json["TagAndValue"] is JArray tagArray)
                        {
                            foreach (var item in tagArray)
                            {
                                string key = item["Item1"]?.ToString() ?? "";
                                string val = item["Item2"]?.ToString() ?? "";

                                fAssetData.TagAndValue.Add(new Tuple<FString, FString>(
                                    new FString(key),
                                    new FString(val)
                                ));
                            }
                        }

                        assetRegistry.fAssetDatas.Add(fAssetData);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine("--- MANUAL INJECTION ERROR ---");
                        Console.WriteLine($"Message: {ex.Message}");
                        Console.WriteLine($"Stack: {ex.StackTrace}");
                        Console.WriteLine("------------------------------");
                        throw;
                    }
                }

                File.WriteAllBytes(outputPath, assetRegistry.Make());

                Console.WriteLine($"Success! File saved to: {outputPath}");
            }
        }
    }
    
}