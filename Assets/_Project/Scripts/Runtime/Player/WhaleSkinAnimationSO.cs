using System;
using UnityEngine;

namespace ChubbyWhale.Player
{
    [Serializable]
    public struct WhaleAnimFrame
    {
        public Sprite sprite;
        public float widthPx;
        public float heightPx;
        public float anchorXPx;
        public float anchorYPx;
        public float frameScale;
    }

    [Serializable]
    public sealed class WhaleAnimClipData
    {
        public string action;
        public bool uniformHeight = true;
        public float medianHeightPx;
        public float scaleMultiplier = 1f;
        public WhaleAnimFrame[] frames = Array.Empty<WhaleAnimFrame>();
    }

    /// <summary>
    /// Pre-baked frame sprites and anchor metadata (from run.json / jump.json / slide.json) for a playable whale skin.
    /// </summary>
    [CreateAssetMenu(fileName = "SkinAnim_New", menuName = "ChubbyWhale/Player/WhaleSkinAnimation")]
    public sealed class WhaleSkinAnimationSO : ScriptableObject
    {
        public string skinId = "default";
        public WhaleAnimClipData run = new WhaleAnimClipData { action = "run", uniformHeight = true };
        public WhaleAnimClipData jump = new WhaleAnimClipData { action = "jump", uniformHeight = true };
        public WhaleAnimClipData slide = new WhaleAnimClipData { action = "slide", uniformHeight = true };

        public WhaleAnimClipData GetClip(string action)
        {
            return action switch
            {
                "run" => run,
                "jump" => jump,
                "slide" => slide,
                _ => null
            };
        }
    }
}
