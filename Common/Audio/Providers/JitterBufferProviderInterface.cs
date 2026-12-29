using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus.Core;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility.Speex;
using NAudio.Wave;
using NLog;
using System;
using System.Buffers;
using System.Diagnostics;
using System.Threading;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;

using ClientAudioJitter = JitterBuffer<ClientAudio>;

public sealed class JitterBufferProviderInterface : IDisposable
{

    public static readonly TimeSpan JITTER_MS = TimeSpan.FromMilliseconds(400);

    // Silent for this long, the next packet starts afresh, whatever its number is.
    private static readonly TimeSpan EndOfTransmission = TimeSpan.FromMilliseconds(400);

    // Nobody loses this much and goes on in the same transmission. The numbers come from another player's program.
    private const long LongestGapMs = 1000;

    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly ClientAudioJitter _jitter = new(Constants.OUTPUT_AUDIO_LENGTH_MS);
    private readonly OpusDecoder _decoder = OpusDecoder.Create(Constants.OUTPUT_SAMPLE_RATE, 1);

    // For decoder stability, we cache the decoded samples.
    // The audio metadata can be kept separate.
    // We also assume that any changes would be 'minor', ie change in ambient volume etc,
    // Since a given jitter buffer should be bound to a particular receiver.
    private float[] _samples = new float[Constants.OUTPUT_SEGMENT_FRAMES];
    private int _buffered = 0;

    private TransmissionDescriptor _descriptor = new() { Receivers = [] };

    private TimeSpan _silence;
    private bool disposedValue;

    // A client can leave while the sound thread decodes them. Freeing the decoder under it crashes the program.
    private readonly Lock _decoderLock = new();
    private readonly Lock _lock = new();

    public JitterBufferProviderInterface(WaveFormat waveFormat)
    {
        WaveFormat = waveFormat;
    }

    public WaveFormat WaveFormat { get; }

    private static readonly ArrayPool<float> PCMPool = ArrayPool<float>.Shared;

    /// <returns>False if there is nothing more to play now.</returns>
    bool TryGet(TimeSpan desired, out ClientAudioJitter.Status status, out ClientAudioJitter.Packet packet)
    {
        lock (_lock)
        {
            // Asking an empty buffer moves its position on, away from what comes next.
            if (_jitter.Gap is not { } gap)
            {
                status = default;
                packet = null;
                if (_silence < EndOfTransmission && _silence + desired >= EndOfTransmission) _jitter.Reset();
                _silence += desired;
                return false;
            }

            // The time that is missing has passed already, or is made up.
            if (gap > LongestGapMs) _jitter.Skip(gap);
            else if (gap > 0 && _silence > TimeSpan.Zero) _jitter.Skip(Math.Min(gap, (long)_silence.TotalMilliseconds));
            _silence = TimeSpan.Zero;

            status = _jitter.Get(Math.Max(1, (int)Math.Ceiling(desired.TotalMilliseconds)), out packet);
            _jitter.Tick();
            return true;
        }
    }

    void Put(ClientAudioJitter.Packet packet)
    {
        lock (_lock)
        {
            _jitter.Put(packet);
        }
    }

    int Read(Span<float> samples)
    {
        // First, drain from what we have currently buffered.
        var totalDecoded = DrainFromCache(samples);

        while (totalDecoded < samples.Length)
        {
            Debug.Assert(_buffered == 0);

            // If we're entering here, then we've drained any pending audio.
            // Hydrate from the jitter queue best we can.
            var destination = samples.Slice(totalDecoded);
            var desiredDuration = Constants.SamplesToTimeSpan(destination.Length, _decoder.OutputSamplingRate);
            if (!TryGet(desiredDuration, out var status, out var packet)) break;

            switch (status)
            {
                case ClientAudioJitter.Status.OK:
                    {
                        var availableSamples = TimeSpan.FromMilliseconds(packet.span).TotalSamples(_decoder.OutputSamplingRate);

                        if (availableSamples <= destination.Length)
                        {
                            // Will consume the whole packet - direct to target.
                            var decoded = _decoder.DecodeFloat(packet.Data.EncodedAudio, destination.Slice(0, availableSamples));
                            Debug.Assert(decoded == availableSamples);

                            // Extend the current range.
                            totalDecoded += decoded;
                        }
                        else
                        {
                            Debug.Assert(_buffered == 0);
                            // Intermediate buffer required.
                            if (_samples.Length < availableSamples)
                            {
                                Array.Resize(ref _samples, availableSamples);
                            }

                            _buffered = _decoder.DecodeFloat(packet.Data.EncodedAudio, _samples.AsSpan(0, availableSamples));
                            Debug.Assert(_buffered == availableSamples);

                            var copied = DrainFromCache(destination);
                            Debug.Assert(copied == destination.Length);

                            totalDecoded += copied;

                            // The packet had more audio than the caller was able to chew - we should be exiting the loop.
                        }

                        _descriptor = new()
                        {
                            Ambient = packet.Data.Ambient,
                            Guid = packet.Data.ClientGuid,
                            OriginalClientGuid = packet.Data.OriginalClientGuid,
                            Receivers = packet.Data.Receivers,
                        };
                    }
                    break;

                case ClientAudioJitter.Status.Insertion:
                    {
                        // speex jitter wants interpolation, let's give it.
                        var requestedSamples = TimeSpan.FromMilliseconds(packet.span).TotalSamples(_decoder.OutputSamplingRate);
                        Debug.Assert(requestedSamples > 0);
                        if (requestedSamples <= destination.Length)
                        {
                            // Assume continuity with the previous audio settings.
                            destination.Slice(0, requestedSamples).Clear();
                            totalDecoded += requestedSamples;
                        }
                        else
                        {
                            // Need to buffer the insert!
                            Debug.Assert(_buffered == 0);
                            // Since we're just faking out the data here...
                            destination.Clear();

                            totalDecoded += destination.Length;

                            _buffered = requestedSamples - destination.Length;
                            if (_samples.Length < _buffered)
                            {
                                Array.Resize(ref _samples, _buffered);
                            }

                            _samples.AsSpan(0, _buffered).Clear();
                        }
                    }
                    break;
                case ClientAudioJitter.Status.Missing:
                    {
                        // A later packet is waiting, or TryGet would have stopped.
                        var availableSamples = TimeSpan.FromMilliseconds(packet.span).TotalSamples(_decoder.OutputSamplingRate);

                        // Proper missing packet - need to tell the decoder.
                        var frameSize = 0;
                        foreach (var frameSpan in OpusDecoder.FrameSizes)
                        {
                            var frameSamples = frameSpan.TotalSamples(_decoder.OutputSamplingRate);
                            if (availableSamples >= frameSamples)
                            {
                                frameSize = frameSamples;
                                break;
                            }
                        }

                        var remainingPostFrame = availableSamples - frameSize;
                        if (availableSamples <= destination.Length)
                        {
                            // Everything fits.
                            if (frameSize > 0)
                            {
                                // And we can notify the decoder.
                                var decoded = _decoder.DecodeFloat(ReadOnlySpan<byte>.Empty, destination.Slice(0, frameSize));
                                Debug.Assert(decoded == frameSize);
                            }

                            // Zero out the remainder.
                            destination.Slice(frameSize, remainingPostFrame).Clear();
                            totalDecoded += availableSamples;
                        }
                        else
                        {
                            Debug.Assert(_buffered == 0);
                            // Need to buffer the missing packet!
                            if (_samples.Length < availableSamples)
                            {
                                Array.Resize(ref _samples, availableSamples);
                            }

                            if (frameSize > 0)
                            {
                                _buffered = _decoder.DecodeFloat(ReadOnlySpan<byte>.Empty, _samples.AsSpan(0, frameSize));
                                Debug.Assert(_buffered == frameSize);
                            }

                            _samples.AsSpan(frameSize, remainingPostFrame).Clear();
                            _buffered += remainingPostFrame;
                            var copied = DrainFromCache(destination);
                            totalDecoded += copied;
                        }
                    }
                    break;
            }
        }

        return totalDecoded;
    }

    public JitterFrame Read(TimeSpan duration)
    {
        var pcmBuffer = new Helpers.PooledArray<float>(duration.TotalSamples(_decoder.OutputSamplingRate));
        lock (_decoderLock)
        {
            try
            {
                pcmBuffer.Length = disposedValue ? 0 : Read(pcmBuffer.Span);
            }
            catch (Exception e)
            {
                // Somebody sends broken packets. An exception here would end playback for everyone else too.
                Logger.Warn(e, "Unable to decode a voice");
                pcmBuffer.Length = 0;
                _buffered = 0;
                lock (_lock)
                {
                    _jitter.Reset();
                }
            }
        }

        return new()
        {
            Descriptor = _descriptor with { },
            Voice = pcmBuffer
        };
    }

    public void AddSamples(ClientAudio audio)
    {
        // External tools (like DCS radio) may send data at their own rhythm.
        // Assuming it's constant (at least), we should be able to honor them just fine.
        //Debug.Assert(jitterBufferAudio.Audio.Length == Constants.OUTPUT_SEGMENT_FRAMES);

        // We cannot decode here since we may have out of order packets...
        var duration = Constants.SamplesToTimeSpan(OpusPacket.GetSamplesCount(audio.EncodedAudio, _decoder.OutputSamplingRate), _decoder.OutputSamplingRate);
        if (duration.TotalMilliseconds < 1) return; // Not Opus.

        var timestamp = (long)audio.PacketNumber * (long)duration.TotalMilliseconds;
        Put(new()
        {
            Data = audio,
            timestamp = timestamp,
            span = (long)duration.TotalMilliseconds,
        });
    }

    private int DrainFromCache(Span<float> destination)
    {
        // Copy the requested amount from the buffer into the destination
        // Shift elements in our array so they're at the front.
        var copiedCount = Math.Min(_buffered, destination.Length);
        _samples.AsSpan(0, copiedCount).CopyTo(destination);
        Array.Copy(_samples, copiedCount, _samples, 0, _buffered - copiedCount);
        _buffered = _buffered - copiedCount;

        return copiedCount;
    }

    private void Dispose(bool disposing)
    {
        if (!disposedValue)
        {
            if (disposing)
            {
                lock (_decoderLock)
                {
                    disposedValue = true;
                    _decoder.Dispose();
                }
            }

            disposedValue = true;
        }
    }

    public void Dispose()
    {
        // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }
}