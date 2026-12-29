using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
/// <summary>
/// UI基类
/// </summary>
public class UIBase<T> : SingleMono<T> , IUI where T : UIBase<T> 
{
    public bool show;
    private Animator animator;

    protected virtual void Awake()
    {
        base.Awake();
        animator = GetComponent<Animator>();
    }

    protected virtual void Start()
    {
        gameObject.SetActive(show);
    }

    /// <summary>
    /// 显示UI
    /// </summary>
    public virtual void Enter()
    {
        gameObject.SetActive(true);

        // 没有动画可播（组件删了 / 被禁用 / 没有这个状态）→ 直接显示，不用等
        if (!CanPlay("FadeIn")) return;

        // 菜单打开时游戏可能是暂停状态（Time.timeScale = 0），
        // Animator 默认跟着 timeScale 走，改成 UnscaledTime 才能在暂停时照常播放
        if (animator != null) animator.updateMode = AnimatorUpdateMode.UnscaledTime;
        if (animator != null) animator.speed = 1f;   // ⚠ 恢复播放速度（有别处会把速度设成 0 定格画面）
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        StartCoroutine(_Enter());
    }
    private IEnumerator _Enter()
    {
        gameObject.SetActive(true);
        PlayStateAnimation("FadeIn");
        yield return new WaitForSecondsRealtime(0.01f);   // 真实时间：暂停时也能继续
        yield return WaitAnimationBreak("FadeIn", 2f);    // 最多等 2 秒，卡住也不会一直挂着
        if (animator != null) animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
    }

    /// <summary>
    /// 隐藏UI
    /// </summary>
    /// <returns></returns>
    public virtual void Exit(Action action)
    {
        // 没有动画可播 → 直接切页面，不等动画
        // （否则会白等 3 秒超时，表现成“点了按钮要等 2~3 秒背包才出来”）
        if (!CanPlay("FadeOut"))
        {
            action?.Invoke();
            gameObject.SetActive(false);
            return;
        }

        if (animator != null) animator.updateMode = AnimatorUpdateMode.UnscaledTime;
        if (animator != null) animator.speed = 1f;   // ⚠ 速度是 0 的话淡出动画永远播不完，回调就永远不执行
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        StartCoroutine(_Exit(action));
    }
    private IEnumerator _Exit(Action action)
    {
        PlayStateAnimation("FadeOut");
        yield return new WaitForSecondsRealtime(0.05f);   // 真实时间
        yield return WaitAnimationBreak("FadeOut", 3f);   // 最多等 3 秒，保证回调一定执行
        action?.Invoke();
        gameObject.SetActive(false);
    }

    /// <summary>
    /// 等动画播完（带超时）。
    /// 用 WaitUntil 的话，只要动画因为任何原因没播完（速度被设成 0、状态名不对……），
    /// 后面的回调就永远不会执行 —— 表现成“点了按钮没反应”，所以必须有超时兜底。
    /// </summary>
    private IEnumerator WaitAnimationBreak(string stateName, float timeout)
    {
        float t = 0f;
        while (!IsAnimationBreak(stateName) && t < timeout)
        {
            t += Time.unscaledDeltaTime;
            yield return null;
        }
    }

    /// <summary>
    /// 播放动画
    /// </summary>
    public void PlayStateAnimation(string animationName)
    {
        if (animator == null || !animator.enabled) return;

        int hash = Animator.StringToHash(animationName);

        // ⚠ 本工程里“淡入”这个状态名被作者拼成了 Fadeln（Fade-l-n），
        //   按 FadeIn 是找不到的 —— 找不到就直接不播，菜单会一直停在透明/错位的开场帧。
        if (!animator.HasState(0, hash))
        {
            if (animationName == "FadeIn" && animator.HasState(0, Animator.StringToHash("Fadeln")))
                hash = Animator.StringToHash("Fadeln");
            else
                return;
        }

        animator.CrossFadeInFixedTime(hash, 0);
    }

    /// <summary>
    /// 这个状态能不能播：有 Animator、组件是启用的、控制器里有这个状态（FadeIn 兼容拼错的 Fadeln）
    /// </summary>
    protected bool CanPlay(string stateName)
    {
        if (animator == null || !animator.enabled) return false;
        if (animator.HasState(0, Animator.StringToHash(stateName))) return true;
        if (stateName == "FadeIn" && animator.HasState(0, Animator.StringToHash("Fadeln"))) return true;
        return false;
    }

    /// <summary>
    /// 动画是否播放完毕
    /// </summary>
    /// <returns></returns>
    protected bool IsAnimationBreak(string stateName)
    {
        if (animator == null) return true;   // 没有动画组件 = 当作已经播完

        AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(0);

        bool nameMatch = info.IsName(stateName);
        if (!nameMatch && stateName == "FadeIn") nameMatch = info.IsName("Fadeln");   // 兜住拼错的名字

        return nameMatch && info.normalizedTime >= 1f && !animator.IsInTransition(0);
    }
}
