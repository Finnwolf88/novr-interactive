// SPDX-License-Identifier: MIT
// Based on Stridemann's force_timeline_sem.c (2026). See LICENSE.
// Explicit layer loaded by NOVR's Vulkan launchers.
// Device creation is the last point at which we can enable this feature.
// No rendering, queue or synchronization functions are intercepted.
#include <vulkan/vk_layer.h>
#include <pthread.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

// SteamVR can create its own Vulkan instances alongside Unity's. The dispatch
// table in the first word of the handle is shared by an instance and all of
// its physical devices. A device has a separate table.
typedef struct Entry {
    void *key;
    VkInstance instance;
    PFN_vkGetInstanceProcAddr gipa;
    PFN_vkGetDeviceProcAddr gdpa;
    struct Entry *next;
} Entry;

static Entry *entries;
static pthread_mutex_t lock = PTHREAD_MUTEX_INITIALIZER;

static void *key_of(const void *handle) {
    void *key = NULL;
    if (handle) memcpy(&key, handle, sizeof(key));
    return key;
}

static void add(Entry *entry, const void *handle) {
    entry->key = key_of(handle);
    pthread_mutex_lock(&lock);
    entry->next = entries;
    entries = entry;
    pthread_mutex_unlock(&lock);
}

static Entry lookup(const void *handle, int remove_entry) {
    Entry out = {0};
    void *key = key_of(handle);
    pthread_mutex_lock(&lock);
    for (Entry **node = &entries; *node; node = &(*node)->next) {
        if ((*node)->key != key) continue;
        Entry *found = *node;
        out = *found;
        if (remove_entry) {
            *node = found->next;
            free(found);
        }
        break;
    }
    pthread_mutex_unlock(&lock);
    return out;
}

static VkResult VKAPI_CALL create_instance(const VkInstanceCreateInfo *info,
        const VkAllocationCallbacks *alloc, VkInstance *out) {
    VkLayerInstanceCreateInfo *chain = (VkLayerInstanceCreateInfo *)info->pNext;
    while (chain && (chain->sType != VK_STRUCTURE_TYPE_LOADER_INSTANCE_CREATE_INFO ||
                     chain->function != VK_LAYER_LINK_INFO))
        chain = (VkLayerInstanceCreateInfo *)chain->pNext;
    if (!chain || !chain->u.pLayerInfo) return VK_ERROR_INITIALIZATION_FAILED;
    PFN_vkGetInstanceProcAddr next = chain->u.pLayerInfo->pfnNextGetInstanceProcAddr;
    chain->u.pLayerInfo = chain->u.pLayerInfo->pNext;
    PFN_vkCreateInstance create = (PFN_vkCreateInstance)next(NULL, "vkCreateInstance");
    if (!create) return VK_ERROR_INITIALIZATION_FAILED;
    Entry *entry = calloc(1, sizeof(*entry));
    if (!entry) return VK_ERROR_OUT_OF_HOST_MEMORY;
    VkResult result = create(info, alloc, out);
    if (result != VK_SUCCESS) { free(entry); return result; }
    entry->instance = *out;
    entry->gipa = next;
    add(entry, *out);
    return result;
}

static void VKAPI_CALL destroy_instance(VkInstance instance, const VkAllocationCallbacks *alloc) {
    Entry entry = lookup(instance, 1);
    if (entry.gipa) ((PFN_vkDestroyInstance)entry.gipa(instance, "vkDestroyInstance"))(instance, alloc);
}

static VkResult with_timeline(PFN_vkCreateDevice next, VkPhysicalDevice physical,
        const VkDeviceCreateInfo *info, const VkAllocationCallbacks *alloc, VkDevice *out) {
    VkDeviceCreateInfo copy = *info;
    VkPhysicalDeviceTimelineSemaphoreFeatures timeline = {
        .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_TIMELINE_SEMAPHORE_FEATURES,
        .pNext = (void *)info->pNext, .timelineSemaphore = VK_TRUE
    };
    // Vulkan 1.2 may already supply this feature through the aggregate struct.
    // Never duplicate either structure or write into a caller's const chain.
    const VkBool32 *enabled = NULL;
    for (const VkBaseInStructure *p = info->pNext; p; p = p->pNext) {
        if (p->sType == VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_TIMELINE_SEMAPHORE_FEATURES)
            enabled = &((const VkPhysicalDeviceTimelineSemaphoreFeatures *)p)->timelineSemaphore;
        if (p->sType == VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_2_FEATURES)
            enabled = &((const VkPhysicalDeviceVulkan12Features *)p)->timelineSemaphore;
    }
    if (enabled && !*enabled) {
        fprintf(stderr, "[NOVR] Vulkan device explicitly disables timeline semaphores. SteamVR requires them.\n");
        return VK_ERROR_FEATURE_NOT_PRESENT;
    }
    if (!enabled) copy.pNext = &timeline;
    // The Wine OpenXR bridge also needs the Linux external-fence commands.
    // Keep the native path independent of these two device extensions.
    const char *proton = getenv("NOVR_PROTON_VULKAN");
    const char *required[] = {
        VK_KHR_TIMELINE_SEMAPHORE_EXTENSION_NAME,
        VK_KHR_EXTERNAL_FENCE_EXTENSION_NAME,
        VK_KHR_EXTERNAL_FENCE_FD_EXTENSION_NAME
    };
    const uint32_t required_count = proton && !strcmp(proton, "1") ? 3u : 1u;
    uint32_t count = info->enabledExtensionCount;
    uint32_t missing = 0;
    for (uint32_t j = 0; j < required_count; ++j) {
        uint32_t i = 0;
        while (i < count && strcmp(required[j], info->ppEnabledExtensionNames[i])) ++i;
        if (i == count) required[missing++] = required[j];
    }
    const char **names = NULL;
    if (missing) {
        if (count > UINT32_MAX - missing || count > SIZE_MAX / sizeof(*names) - missing)
            return VK_ERROR_OUT_OF_HOST_MEMORY;
        names = malloc(((size_t)count + missing) * sizeof(*names));
        if (!names) return VK_ERROR_OUT_OF_HOST_MEMORY;
        if (count) memcpy(names, info->ppEnabledExtensionNames, count * sizeof(*names));
        memcpy(names + count, required, missing * sizeof(*names));
        copy.ppEnabledExtensionNames = names;
        copy.enabledExtensionCount = count + missing;
    }
    VkResult result = next(physical, &copy, alloc, out);
    free(names);
    if (result == VK_SUCCESS)
        fprintf(stderr, "[NOVR] Vulkan timeline semaphores enabled for SteamVR.\n");
    else
        fprintf(stderr, "[NOVR] SteamVR Vulkan device creation failed (%d).\n", result);
    return result;
}

static VkResult VKAPI_CALL create_device(VkPhysicalDevice physical, const VkDeviceCreateInfo *info,
        const VkAllocationCallbacks *alloc, VkDevice *out) {
    VkLayerDeviceCreateInfo *chain = (VkLayerDeviceCreateInfo *)info->pNext;
    while (chain && (chain->sType != VK_STRUCTURE_TYPE_LOADER_DEVICE_CREATE_INFO ||
                     chain->function != VK_LAYER_LINK_INFO))
        chain = (VkLayerDeviceCreateInfo *)chain->pNext;
    Entry parent = lookup(physical, 0);
    if (!parent.instance || !chain || !chain->u.pLayerInfo) return VK_ERROR_INITIALIZATION_FAILED;
    VkLayerDeviceLink *link = chain->u.pLayerInfo;
    chain->u.pLayerInfo = link->pNext;
    PFN_vkCreateDevice create = (PFN_vkCreateDevice)link->pfnNextGetInstanceProcAddr(parent.instance, "vkCreateDevice");
    if (!create || !link->pfnNextGetDeviceProcAddr) return VK_ERROR_INITIALIZATION_FAILED;
    Entry *entry = calloc(1, sizeof(*entry));
    if (!entry) return VK_ERROR_OUT_OF_HOST_MEMORY;
    entry->gdpa = link->pfnNextGetDeviceProcAddr;
    VkResult result = with_timeline(create, physical, info, alloc, out);
    if (result != VK_SUCCESS) { free(entry); return result; }
    add(entry, *out);
    return result;
}

static void VKAPI_CALL destroy_device(VkDevice device, const VkAllocationCallbacks *alloc) {
    Entry entry = lookup(device, 1);
    if (entry.gdpa) ((PFN_vkDestroyDevice)entry.gdpa(device, "vkDestroyDevice"))(device, alloc);
}

static PFN_vkVoidFunction VKAPI_CALL device_proc(VkDevice device, const char *name) {
    if (!strcmp(name, "vkGetDeviceProcAddr")) return (PFN_vkVoidFunction)device_proc;
    if (!strcmp(name, "vkDestroyDevice")) return (PFN_vkVoidFunction)destroy_device;
    Entry entry = lookup(device, 0);
    return entry.gdpa ? entry.gdpa(device, name) : NULL;
}

static PFN_vkVoidFunction VKAPI_CALL instance_proc(VkInstance instance, const char *name) {
    if (!strcmp(name, "vkGetInstanceProcAddr")) return (PFN_vkVoidFunction)instance_proc;
    if (!strcmp(name, "vkGetDeviceProcAddr")) return (PFN_vkVoidFunction)device_proc;
    if (!strcmp(name, "vkCreateInstance")) return (PFN_vkVoidFunction)create_instance;
    if (!strcmp(name, "vkDestroyInstance")) return (PFN_vkVoidFunction)destroy_instance;
    if (!strcmp(name, "vkCreateDevice")) return (PFN_vkVoidFunction)create_device;
    if (!strcmp(name, "vkDestroyDevice")) return (PFN_vkVoidFunction)destroy_device;
    Entry entry = lookup(instance, 0);
    return entry.gipa ? entry.gipa(instance, name) : NULL;
}

VKAPI_ATTR VkResult VKAPI_CALL vkNegotiateLoaderLayerInterfaceVersion(VkNegotiateLayerInterface *iface) {
    if (!iface || iface->sType != LAYER_NEGOTIATE_INTERFACE_STRUCT ||
        iface->loaderLayerInterfaceVersion < 2) return VK_ERROR_INITIALIZATION_FAILED;
    iface->loaderLayerInterfaceVersion = 2;
    iface->pfnGetInstanceProcAddr = instance_proc;
    iface->pfnGetDeviceProcAddr = device_proc;
    iface->pfnGetPhysicalDeviceProcAddr = NULL;
    return VK_SUCCESS;
}
