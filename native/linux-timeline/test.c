// SPDX-License-Identifier: MIT
// Build with cc -pthread -std=c11 test.c -o /tmp/novr-timeline-test
#define _POSIX_C_SOURCE 200809L
#include "timeline.c"
#include <assert.h>

static unsigned created;
static const char *expected[] = {"preserved", VK_KHR_TIMELINE_SEMAPHORE_EXTENSION_NAME,
    VK_KHR_EXTERNAL_FENCE_EXTENSION_NAME, VK_KHR_EXTERNAL_FENCE_FD_EXTENSION_NAME};
static unsigned expected_count = 2;
static VkResult check_device(VkPhysicalDevice gpu, const VkDeviceCreateInfo *info,
                             const VkAllocationCallbacks *a, VkDevice *device) {
    (void)gpu; (void)a; (void)device;
    assert(info->enabledExtensionCount == expected_count);
    for (unsigned i = 0; i < expected_count; ++i)
        assert(!strcmp(info->ppEnabledExtensionNames[i], expected[i]));
    int enabled = 0;
    for (const VkBaseInStructure *p = info->pNext; p; p = p->pNext) {
        if (p->sType == VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_TIMELINE_SEMAPHORE_FEATURES)
            enabled += ((const VkPhysicalDeviceTimelineSemaphoreFeatures *)p)->timelineSemaphore;
        if (p->sType == VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_2_FEATURES)
            enabled += ((const VkPhysicalDeviceVulkan12Features *)p)->timelineSemaphore;
    }
    assert(enabled == 1);
    ++created;
    return VK_SUCCESS;
}

int main(void) {
    assert(unsetenv("NOVR_PROTON_VULKAN") == 0);
    const char *names[] = {"preserved", VK_KHR_TIMELINE_SEMAPHORE_EXTENSION_NAME};
    VkDeviceCreateInfo info = {.sType = VK_STRUCTURE_TYPE_DEVICE_CREATE_INFO,
        .enabledExtensionCount = 1, .ppEnabledExtensionNames = names};
    assert(with_timeline(check_device, NULL, &info, NULL, NULL) == VK_SUCCESS);
    assert(info.enabledExtensionCount == 1 && info.pNext == NULL && info.ppEnabledExtensionNames == names);
    info.enabledExtensionCount = 2;
    VkPhysicalDeviceTimelineSemaphoreFeatures feature = {
        .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_TIMELINE_SEMAPHORE_FEATURES, .timelineSemaphore = VK_TRUE};
    info.pNext = &feature;
    assert(with_timeline(check_device, NULL, &info, NULL, NULL) == VK_SUCCESS);
    VkPhysicalDeviceVulkan12Features aggregate = {
        .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_2_FEATURES, .timelineSemaphore = VK_TRUE};
    info.pNext = &aggregate;
    assert(with_timeline(check_device, NULL, &info, NULL, NULL) == VK_SUCCESS);
    aggregate.timelineSemaphore = VK_FALSE;
    assert(with_timeline(check_device, NULL, &info, NULL, NULL) == VK_ERROR_FEATURE_NOT_PRESENT);
    assert(created == 3 && !aggregate.timelineSemaphore);
    // Only an exact opt-in enables external fences.
    info.pNext = NULL;
    assert(setenv("NOVR_PROTON_VULKAN", "true", 1) == 0);
    assert(with_timeline(check_device, NULL, &info, NULL, NULL) == VK_SUCCESS);
    assert(setenv("NOVR_PROTON_VULKAN", "1", 1) == 0);
    const char *extensions[] = {VK_KHR_TIMELINE_SEMAPHORE_EXTENSION_NAME,
        VK_KHR_EXTERNAL_FENCE_EXTENSION_NAME, VK_KHR_EXTERNAL_FENCE_FD_EXTENSION_NAME};
    for (unsigned mask = 0; mask < 8; ++mask) {
        // Exercise every pre-existing subset in reverse order. Preserve all
        // caller entries first, then append just the missing extensions.
        const char *supplied[4] = {"preserved"};
        expected_count = 1;
        for (int j = 2; j >= 0; --j) {
            if (!(mask & (1u << j))) continue;
            supplied[expected_count] = extensions[j];
            expected[expected_count++] = extensions[j];
        }
        unsigned original = expected_count;
        for (unsigned j = 0; j < 3; ++j)
            if (!(mask & (1u << j))) expected[expected_count++] = extensions[j];
        info.enabledExtensionCount = original;
        info.ppEnabledExtensionNames = supplied;
        assert(with_timeline(check_device, NULL, &info, NULL, NULL) == VK_SUCCESS);
        assert(info.enabledExtensionCount == original && info.ppEnabledExtensionNames == supplied);
        for (unsigned j = 0; j < original; ++j) assert(!strcmp(supplied[j], expected[j]));
    }
    info.enabledExtensionCount = 0;
    info.ppEnabledExtensionNames = NULL;
    expected_count = 3;
    memcpy(expected, extensions, sizeof(extensions));
    assert(with_timeline(check_device, NULL, &info, NULL, NULL) == VK_SUCCESS);
    assert(info.enabledExtensionCount == 0 && !info.ppEnabledExtensionNames && !info.pNext);
    assert(created == 13);
    void *dispatch[2] = {&info, &feature};
    for (int i = 0; i < 2; ++i) add(calloc(1, sizeof(Entry)), &dispatch[i]);
    assert(lookup(&dispatch[0], 1).key == &info);
    assert(!lookup(&dispatch[0], 0).key);
    assert(lookup(&dispatch[1], 1).key == &feature);
    assert(!entries);
    puts("PASS timeline feature, Proton external fences, duplicate prevention, caller state and concurrent instances");
}
