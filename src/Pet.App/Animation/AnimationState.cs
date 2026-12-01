namespace Pet.App.Animation;

/// <summary>Character animation states (plan section 3.3).</summary>
public enum AnimationState
{
    /// <summary>Default resting loop with an occasional blink.</summary>
    Idle,

    /// <summary>Bubble open / user typing: attentive.</summary>
    Listening,

    /// <summary>Waiting on the model.</summary>
    Thinking,

    /// <summary>Travelling to a target.</summary>
    Moving,

    /// <summary>Arrived beside a target, arm out.</summary>
    Pointing,

    /// <summary>Step verified / task done; plays briefly.</summary>
    Celebrate,

    /// <summary>Target not found or clarification needed.</summary>
    Confused,

    /// <summary>User paused: sleeping pose.</summary>
    Paused,

    /// <summary>Clicked too often (five times in three seconds): a short pout, then back.</summary>
    Annoyed,

    /// <summary>Music playing and nothing else going on: a happy bob and sway.</summary>
    Grooving,
}
