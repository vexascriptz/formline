# Formline Setup (native preview)
Native WPF setup wizard modeled on the Drop installer, with a 820 × 540 rounded frameless window, compact app selector, progress and finish screens. No Node runtime or end-user build tooling required.

The release feed uses the Formline repository, versioned tags and exact asset URLs with GitHub SHA-256 digests. Only verified packages can be selected. A package is not described as available until an actual release exists. New applications can be discovered from release metadata. The setup itself can download and launch an updated version. No applications are embedded in this preview; recovered private application sources are not included.

Windows CI publishes the standalone unsigned x64 executable. The real application packages still need to be built and published before the wizard can install them. No Windows UI tests have been performed here.
