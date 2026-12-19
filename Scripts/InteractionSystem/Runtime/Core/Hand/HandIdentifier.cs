using UnityEngine;

namespace Shababeek.Interactions.Core
{
    /// <summary>Which hand.</summary>
    public enum HandIdentifier
    {
        Left = 1,
        Right = 2,
        [InspectorName(null)] None = -1
    }
}