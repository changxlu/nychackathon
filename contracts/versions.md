# Runtime versions

- A's case exporter runs on CPython 3.12.14. Python packages are pinned in [pipeline/requirements.txt](../pipeline/requirements.txt).
- A's desktop viewer dependencies are pinned in [pipeline/viewer/package-lock.json](../pipeline/viewer/package-lock.json).
- C's scorer and tools use only the Python standard library, are written for CPython 3.9 or later, and are tested on CPython 3.13.18.
