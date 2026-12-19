#pragma once
#include <cstddef>
#include <cstdint>
namespace novr::foveation
{
// The same opaque camera can submit multiple lists. Count one completed
// stereo frame only after both eyes were restored under a common profile.
// Render callbacks arrive in queue order. Ignore callbacks for older frames,
// accounting for the unsigned wrap of Unity's frame counter.
struct StereoRestores
{
    unsigned long long stereoFrames = 0;
    std::uint32_t lastStereoFrame = 0;

    void Record(std::uint32_t index, unsigned eye, unsigned profile)
    {
        if (eye > 1 || profile > 4) return;
        if (!started || index != frame)
        {
            if (started && index - frame > 0x7fffffffu) return;
            started = true;
            frame = index;
            profiles[0] = profiles[1] = 0;
        }
        if (stereoFrames && lastStereoFrame == index) return;
        profiles[eye] |= 1u << profile;
        if (profiles[0] & profiles[1])
        {
            ++stereoFrames;
            lastStereoFrame = index;
        }
    }
private:
    std::uint32_t frame = 0;
    unsigned profiles[2]{};
    bool started = false;
};

struct ScopeLease
{
    enum State { Free, Queued, Begun, EndedEarly } state = Free;
    bool Acquire()
    {
        if (state != Free) return false;
        state = Queued; return true;
    }
    bool ConsumeBegin()
    {
        if (state != Queued) return false;
        state = Begun; return true;
    }
    bool Retire(bool neverSubmitted)
    {
        if (state != (neverSubmitted ? Queued : Begun)) return false;
        state = Free; return true;
    }
    // Teardown End that raced ahead of a deferred Begin marks the slot so the
    // delayed Begin retires it cleanly instead of latching a fatal error.
    bool MarkEndedBeforeBegin()
    {
        if (state != Queued) return false;
        state = EndedEarly; return true;
    }
    bool ConsumeAbandonedBegin()
    {
        if (state != EndedEarly) return false;
        state = Free; return true;
    }
    void ResetForShutdown() { state = Free; }
};

// Tracks opaque scope handles across Shutdown boundaries and arbitrates
// pending device handoff when InitializeFromTexture races with a queued
// Shutdown on the render thread.
struct SessionLifecycle
{
    std::uint64_t nextScopeToken = 0;
    std::uint64_t shutdownMaxToken = 0;
    std::uint64_t initCount = 0;
    std::uint64_t shutdownCount = 0;

    static constexpr std::uintptr_t EncodeHandle(std::size_t index, std::uint64_t token)
    {
        return (static_cast<std::uintptr_t>(token) << 8) | static_cast<std::uintptr_t>(index + 1);
    }
    static constexpr bool DecodeHandle(std::uintptr_t handle, std::size_t maxCount,
        std::size_t& index, std::uint64_t& token)
    {
        const auto low = static_cast<std::size_t>(handle & 0xFFu);
        token = static_cast<std::uint64_t>(handle >> 8);
        if (low == 0 || low > maxCount || token == 0) return false;
        index = low - 1;
        return true;
    }
    std::uint64_t NextToken() { return ++nextScopeToken; }
    bool IsFromShutdownSession(std::uint64_t token) const
    {
        return token != 0 && token <= shutdownMaxToken;
    }
    void OnInitialize() { ++initCount; }
    // Returns true if a newer InitializeFromTexture has already arrived and
    // its pendingDevice must be preserved for the upcoming Probe event.
    bool OnShutdown()
    {
        shutdownMaxToken = nextScopeToken;
        if (shutdownCount < initCount) ++shutdownCount;
        return shutdownCount < initCount;
    }
};
}
