using System;
using System.Runtime.InteropServices;

namespace Aura
{
    // The equalizer as a Media Foundation audio effect (an "MFT"), handed to the media engine with
    // IMFMediaEngineEx::InsertAudioEffect. It changes the sound in place and passes the same sample on.
    // The method order of each interface below is Windows' own (mftransform.h, mfobjects.h,
    // mfmediaengine.h) — it must not change.
    public static class EqCom
    {
        [ComImport, Guid("44AE0FA8-EA31-4109-8D2E-4CAE4997C555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMFMediaType
        {
            void GetItem(); void GetItemType(); void CompareItem(); void Compare();
            [PreserveSig] int GetUINT32([In] ref Guid key, out int value);                  // 8
            void GetUINT64(); void GetDouble();
            [PreserveSig] int GetGUID([In] ref Guid key, out Guid value);                   // 11
            void GetStringLength(); void GetString(); void GetAllocatedString(); void GetBlobSize(); void GetBlob(); void GetAllocatedBlob(); void GetUnknown();
            void SetItem(); void DeleteItem(); void DeleteAllItems();
            [PreserveSig] int SetUINT32([In] ref Guid key, int value);                      // 22
            void SetUINT64(); void SetDouble();
            [PreserveSig] int SetGUID([In] ref Guid key, [In] ref Guid value);              // 25
            void SetString(); void SetBlob(); void SetUnknown(); void LockStore(); void UnlockStore(); void GetCount(); void GetItemByIndex();
            [PreserveSig] int CopyAllItems(IMFMediaType dest);                              // 33
            void GetMajorType(); void IsCompressedFormat(); void IsEqual(); void GetRepresentation(); void FreeRepresentation();
        }

        [ComImport, Guid("C40A00F2-B93A-4D80-AE8C-5A1C634F58E4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMFSample
        {
            void GetItem(); void GetItemType(); void CompareItem(); void Compare(); void GetUINT32(); void GetUINT64(); void GetDouble(); void GetGUID();
            void GetStringLength(); void GetString(); void GetAllocatedString(); void GetBlobSize(); void GetBlob(); void GetAllocatedBlob(); void GetUnknown();
            void SetItem(); void DeleteItem(); void DeleteAllItems(); void SetUINT32(); void SetUINT64(); void SetDouble(); void SetGUID(); void SetString(); void SetBlob(); void SetUnknown();
            void LockStore(); void UnlockStore(); void GetCount(); void GetItemByIndex(); void CopyAllItems();
            void GetSampleFlags(); void SetSampleFlags(); void GetSampleTime(); void SetSampleTime(); void GetSampleDuration(); void SetSampleDuration();
            void GetBufferCount(); void GetBufferByIndex();
            [PreserveSig] int ConvertToContiguousBuffer(out IMFMediaBuffer buffer);         // 42
        }

        [ComImport, Guid("045FA593-8799-42B8-BC8D-8968C6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMFMediaBuffer
        {
            [PreserveSig] int Lock(out IntPtr data, out int max, out int current);
            [PreserveSig] int Unlock();
            [PreserveSig] int GetCurrentLength(out int length);
        }

        [StructLayout(LayoutKind.Sequential)] public struct InStreamInfo { public long MaxLatency; public int Flags, Size, MaxLookahead, Alignment; }
        [StructLayout(LayoutKind.Sequential)] public struct OutStreamInfo { public int Flags, Size, Alignment; }
        [StructLayout(LayoutKind.Sequential)] public struct OutBuffer { public int StreamId; public IntPtr Sample; public int Status; public IntPtr Events; }

        [ComImport, Guid("BF94C121-5B05-4E6F-8000-BA598961414D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMFTransform
        {
            [PreserveSig] int GetStreamLimits(out int inMin, out int inMax, out int outMin, out int outMax);
            [PreserveSig] int GetStreamCount(out int inputs, out int outputs);
            [PreserveSig] int GetStreamIDs(int inSize, IntPtr inIds, int outSize, IntPtr outIds);
            [PreserveSig] int GetInputStreamInfo(int id, out InStreamInfo info);
            [PreserveSig] int GetOutputStreamInfo(int id, out OutStreamInfo info);
            [PreserveSig] int GetAttributes(out IntPtr attributes);
            [PreserveSig] int GetInputStreamAttributes(int id, out IntPtr attributes);
            [PreserveSig] int GetOutputStreamAttributes(int id, out IntPtr attributes);
            [PreserveSig] int DeleteInputStream(int id);
            [PreserveSig] int AddInputStreams(int count, IntPtr ids);
            [PreserveSig] int GetInputAvailableType(int id, int index, out IMFMediaType type);
            [PreserveSig] int GetOutputAvailableType(int id, int index, out IMFMediaType type);
            [PreserveSig] int SetInputType(int id, IMFMediaType type, int flags);
            [PreserveSig] int SetOutputType(int id, IMFMediaType type, int flags);
            [PreserveSig] int GetInputCurrentType(int id, out IMFMediaType type);
            [PreserveSig] int GetOutputCurrentType(int id, out IMFMediaType type);
            [PreserveSig] int GetInputStatus(int id, out int flags);
            [PreserveSig] int GetOutputStatus(out int flags);
            [PreserveSig] int SetOutputBounds(long lower, long upper);
            [PreserveSig] int ProcessEvent(int id, IntPtr ev);
            [PreserveSig] int ProcessMessage(int message, IntPtr param);
            [PreserveSig] int ProcessInput(int id, IMFSample sample, int flags);
            [PreserveSig] int ProcessOutput(int flags, int count, IntPtr buffers, out int status);
        }

        // IMFMediaEngine's 42 methods, then IMFMediaEngineEx's up to RemoveAllEffects
        [ComImport, Guid("83015EAD-B1E6-40D0-A98A-37145FFE1AD1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMFMediaEngineEx
        {
            void E01(); void E02(); void E03(); void E04(); void E05(); void E06(); void E07(); void E08(); void E09(); void E10();
            void E11(); void E12(); void E13(); void E14(); void E15(); void E16(); void E17(); void E18(); void E19(); void E20();
            void E21(); void E22(); void E23(); void E24(); void E25(); void E26(); void E27(); void E28(); void E29(); void E30();
            void E31(); void E32(); void E33(); void E34(); void E35(); void E36(); void E37(); void E38(); void E39(); void E40();
            void E41(); void E42();
            void SetSourceFromByteStream(); void GetStatistics(); void UpdateVideoStream(); void GetBalance(); void SetBalance(); void IsPlaybackRateSupported();
            void FrameStep(); void GetResourceCharacteristics(); void GetPresentationAttribute(); void GetNumberOfStreams(); void GetStreamAttribute();
            void GetStreamSelection(); void SetStreamSelection(); void ApplyStreamSelections(); void IsProtected(); void InsertVideoEffect();
            [PreserveSig] int InsertAudioEffect([MarshalAs(UnmanagedType.IUnknown)] object effect, int optional);
            [PreserveSig] int RemoveAllEffects();
        }

        [DllImport("mfplat.dll")] public static extern int MFCreateMediaType(out IMFMediaType type);

        public const int E_NOTIMPL = unchecked((int)0x80004001), E_POINTER = unchecked((int)0x80004003);
        public const int MF_E_INVALIDSTREAMNUMBER = unchecked((int)0xC00D36B3), MF_E_INVALIDMEDIATYPE = unchecked((int)0xC00D36B4);
        public const int MF_E_NOTACCEPTING = unchecked((int)0xC00D36B5), MF_E_NO_MORE_TYPES = unchecked((int)0xC00D36B9);
        public const int MF_E_TRANSFORM_TYPE_NOT_SET = unchecked((int)0xC00D6D60), MF_E_TRANSFORM_NEED_MORE_INPUT = unchecked((int)0xC00D6D72);
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public sealed class EqEffect : EqCom.IMFTransform
    {
        readonly object gate = new object();
        readonly EqCore core = new EqCore();
        EqCom.IMFMediaType inType, outType;
        EqCom.IMFSample pending;

        static EqCore.Fmt? Read(EqCom.IMFMediaType t)
        {
            if (t == null) return null;
            Guid major = Mf.MajorType, sub = Mf.SubType, ch = Mf.Channels, rate = Mf.Rate, bits = Mf.Bits;
            if (t.GetGUID(ref major, out var mj) < 0 || mj != Mf.Audio) return null;
            if (t.GetGUID(ref sub, out var st) < 0) return null;
            if (st != Mf.Float && st != Mf.Pcm) return null;
            if (t.GetUINT32(ref ch, out int c) < 0) c = 0;
            if (t.GetUINT32(ref rate, out int r) < 0) r = 0;
            if (t.GetUINT32(ref bits, out int b) < 0) b = 0;
            // float sound is always 32-bit; a type that doesn't say so is still taken
            if (st == Mf.Float && b == 0) b = 32;
            return new EqCore.Fmt { Float = st == Mf.Float, Bits = b, Channels = c, Rate = r };
        }

        // a type to offer: the one already set on the other side, or "float audio" for the loader to fill in
        static int Offer(int index, EqCom.IMFMediaType other, out EqCom.IMFMediaType type)
        {
            type = null;
            if (index > (other != null ? 0 : 1)) return EqCom.MF_E_NO_MORE_TYPES;
            int hr = EqCom.MFCreateMediaType(out type);
            if (hr < 0) return hr;
            if (other != null) return other.CopyAllItems(type);
            Guid major = Mf.MajorType, sub = Mf.SubType, audio = Mf.Audio, kind = index == 0 ? Mf.Float : Mf.Pcm;
            type.SetGUID(ref major, ref audio);
            type.SetGUID(ref sub, ref kind);
            return 0;
        }

        public int GetStreamLimits(out int inMin, out int inMax, out int outMin, out int outMax) { inMin = inMax = outMin = outMax = 1; return 0; }
        public int GetStreamCount(out int inputs, out int outputs) { inputs = outputs = 1; return 0; }
        public int GetStreamIDs(int inSize, IntPtr inIds, int outSize, IntPtr outIds) => EqCom.E_NOTIMPL;

        public int GetInputStreamInfo(int id, out EqCom.InStreamInfo info)
        {
            info = default(EqCom.InStreamInfo);
            if (id != 0) return EqCom.MF_E_INVALIDSTREAMNUMBER;
            lock (gate) { var f = core.In; info.Size = f == null ? 0 : f.Value.Channels * f.Value.Bits / 8; }
            info.Flags = 0x1;           // whole samples
            return 0;
        }

        public int GetOutputStreamInfo(int id, out EqCom.OutStreamInfo info)
        {
            info = default(EqCom.OutStreamInfo);
            if (id != 0) return EqCom.MF_E_INVALIDSTREAMNUMBER;
            lock (gate) { var f = core.In; info.Size = f == null ? 0 : f.Value.Channels * f.Value.Bits / 8; }
            info.Flags = 0x1 | 0x100;   // whole samples; this effect hands back its own (the same) sample
            return 0;
        }

        public int GetAttributes(out IntPtr attributes) { attributes = IntPtr.Zero; return EqCom.E_NOTIMPL; }
        public int GetInputStreamAttributes(int id, out IntPtr attributes) { attributes = IntPtr.Zero; return EqCom.E_NOTIMPL; }
        public int GetOutputStreamAttributes(int id, out IntPtr attributes) { attributes = IntPtr.Zero; return EqCom.E_NOTIMPL; }
        public int DeleteInputStream(int id) => EqCom.E_NOTIMPL;
        public int AddInputStreams(int count, IntPtr ids) => EqCom.E_NOTIMPL;

        public int GetInputAvailableType(int id, int index, out EqCom.IMFMediaType type)
        {
            type = null;
            if (id != 0) return EqCom.MF_E_INVALIDSTREAMNUMBER;
            try { lock (gate) return Offer(index, outType, out type); } catch (Exception e) { return Fail(e); }
        }

        public int GetOutputAvailableType(int id, int index, out EqCom.IMFMediaType type)
        {
            type = null;
            if (id != 0) return EqCom.MF_E_INVALIDSTREAMNUMBER;
            try { lock (gate) return Offer(index, inType, out type); } catch (Exception e) { return Fail(e); }
        }

        public int SetInputType(int id, EqCom.IMFMediaType type, int flags)
        {
            if (id != 0) return EqCom.MF_E_INVALIDSTREAMNUMBER;
            try
            {
                lock (gate)
                {
                    if (pending != null) return EqCom.MF_E_NOTACCEPTING;
                    var f = Read(type);
                    if (type != null && (f == null || !core.CanTakeIn(f.Value))) return EqCom.MF_E_INVALIDMEDIATYPE;
                    if ((flags & 1) != 0) return 0;       // only asking
                    inType = type; core.SetIn(f);
                    return 0;
                }
            }
            catch (Exception e) { return Fail(e); }
        }

        public int SetOutputType(int id, EqCom.IMFMediaType type, int flags)
        {
            if (id != 0) return EqCom.MF_E_INVALIDSTREAMNUMBER;
            try
            {
                lock (gate)
                {
                    if (pending != null) return EqCom.MF_E_NOTACCEPTING;
                    var f = Read(type);
                    if (type != null && (f == null || !core.CanGiveOut(f.Value))) return EqCom.MF_E_INVALIDMEDIATYPE;
                    if ((flags & 1) != 0) return 0;
                    outType = type; core.SetOut(f);
                    return 0;
                }
            }
            catch (Exception e) { return Fail(e); }
        }

        public int GetInputCurrentType(int id, out EqCom.IMFMediaType type)
        {
            lock (gate) type = inType;
            return id != 0 ? EqCom.MF_E_INVALIDSTREAMNUMBER : type == null ? EqCom.MF_E_TRANSFORM_TYPE_NOT_SET : 0;
        }

        public int GetOutputCurrentType(int id, out EqCom.IMFMediaType type)
        {
            lock (gate) type = outType;
            return id != 0 ? EqCom.MF_E_INVALIDSTREAMNUMBER : type == null ? EqCom.MF_E_TRANSFORM_TYPE_NOT_SET : 0;
        }

        public int GetInputStatus(int id, out int flags)
        {
            lock (gate) flags = pending == null ? 1 : 0;        // ready for more
            return id != 0 ? EqCom.MF_E_INVALIDSTREAMNUMBER : 0;
        }

        public int GetOutputStatus(out int flags) { lock (gate) flags = pending != null ? 1 : 0; return 0; }
        public int SetOutputBounds(long lower, long upper) => EqCom.E_NOTIMPL;
        public int ProcessEvent(int id, IntPtr ev) => EqCom.E_NOTIMPL;

        public int ProcessMessage(int message, IntPtr param)
        {
            lock (gate)
            {
                if (message == 0) { Drop(); core.Dsp.Reset(); }                 // flush (a jump in the song)
                else if (message == 0x10000003) core.Dsp.Reset();              // the start of a new stream
            }
            return 0;
        }

        public int ProcessInput(int id, EqCom.IMFSample sample, int flags)
        {
            if (id != 0) return EqCom.MF_E_INVALIDSTREAMNUMBER;
            if (sample == null) return EqCom.E_POINTER;
            lock (gate)
            {
                if (core.In == null || core.Out == null) return EqCom.MF_E_TRANSFORM_TYPE_NOT_SET;
                if (pending != null) return EqCom.MF_E_NOTACCEPTING;
                pending = sample;
                return 0;
            }
        }

        public int ProcessOutput(int flags, int count, IntPtr buffers, out int status)
        {
            status = 0;
            if (count != 1 || buffers == IntPtr.Zero) return EqCom.E_POINTER;
            EqCom.IMFSample s;
            lock (gate) { s = pending; pending = null; }
            if (s == null) return EqCom.MF_E_TRANSFORM_NEED_MORE_INPUT;
            try
            {
                // change the sound in place; if anything goes wrong it's passed on as it was
                if (s.ConvertToContiguousBuffer(out var buf) >= 0 && buf != null)
                {
                    if (buf.Lock(out var data, out _, out int len) >= 0)
                    {
                        try { lock (gate) core.Process(data, len); }
                        catch (Exception e) { Broken(e); }
                        finally { buf.Unlock(); }
                    }
                    Marshal.ReleaseComObject(buf);
                }
            }
            catch (Exception e) { Broken(e); }
            var ob = (EqCom.OutBuffer)Marshal.PtrToStructure(buffers, typeof(EqCom.OutBuffer));
            ob.Sample = Marshal.GetComInterfaceForObject(s, typeof(EqCom.IMFSample));   // the caller now owns this reference
            ob.Status = 0;
            Marshal.StructureToPtr(ob, buffers, false);
            Marshal.ReleaseComObject(s);
            return 0;
        }

        void Drop() { if (pending != null) { Marshal.ReleaseComObject(pending); pending = null; } }

        static int Fail(Exception e) { App.Log("equalizer: " + e.Message); return Marshal.GetHRForException(e) is int hr && hr < 0 ? hr : unchecked((int)0x80004005); }

        // something in the sound processing failed: the equalizer turns itself off rather than risk the music
        static bool broke;
        static void Broken(Exception e)
        {
            if (broke) return;
            broke = true;
            App.Log("equalizer stopped: " + e);
            Eq.Set(-1, null);
            Eq.Failed = true;
        }
    }
}
