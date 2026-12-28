#if TIA_V19
namespace Siemens.Engineering.SW.Blocks
{
    /// <summary>
    /// Compile-time shim for TIA Portal V19: S7DCL document import (ImportDocumentOptions)
    /// was introduced in TIA Portal V20. Runtime guards reject document-import calls on V19.
    /// </summary>
    public enum ImportDocumentOptions
    {
        None = 0,
        Override = 1,
        SkipInactiveCultures = 2,
        ActivateInactiveCultures = 3
    }
}
#endif
