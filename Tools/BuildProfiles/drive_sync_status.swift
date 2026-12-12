import Foundation

// File Provider exposes these values for Google Drive for desktop. An absent
// or inconsistent value is deliberately not treated as an uploaded backup.
guard CommandLine.arguments.count == 2 ||
      (CommandLine.arguments.count == 3 && CommandLine.arguments[2] == "--evict") else {
    fputs("usage: drive_sync_status.swift FILE [--evict]\n", stderr)
    exit(1)
}

do {
    let url = URL(fileURLWithPath: CommandLine.arguments[1])
    let values = try url.resourceValues(forKeys: [
        .isUbiquitousItemKey, .ubiquitousItemIsUploadedKey,
        .ubiquitousItemIsUploadingKey, .ubiquitousItemUploadingErrorKey,
        .ubiquitousItemHasUnresolvedConflictsKey
    ])
    guard values.isUbiquitousItem == true,
          let uploaded = values.ubiquitousItemIsUploaded,
          let uploading = values.ubiquitousItemIsUploading,
          let conflicts = values.ubiquitousItemHasUnresolvedConflicts else {
        print("unknown")
        exit(1)
    }
    if values.ubiquitousItemUploadingError != nil || conflicts {
        print("error")
        exit(1)
    }
    if uploaded && !uploading {
        if CommandLine.arguments.count == 3 {
            // File Provider refuses eviction when edits are not yet uploaded.
            try FileManager.default.evictUbiquitousItem(at: url)
            print("evicted")
            exit(0)
        }
        print("uploaded")
        exit(0)
    }
    print("pending")
    exit(2)
} catch {
    fputs("Cannot read File Provider status: \(error.localizedDescription)\n", stderr)
    exit(1)
}
