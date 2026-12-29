using UnityEngine;

/// <summary>
/// MonoBehaviour 单例基类。用法：public class Foo : SingleMono&lt;Foo&gt;，外部用 Foo.Instance。
///
/// 和 SingleTon&lt;T&gt; 的区别：这个挂在 GameObject 上（能用 transform、能收 Update），
/// SingleTon&lt;T&gt; 是纯 C# 对象（只能存数据、调方法）。
///
/// 两个踩过的坑：
///   ① 清理方法必须叫 OnDestroy。原来拼成了 OnDestory，Unity 永远不会调用，
///      Instance 就永远清不掉——表现为「切场景后 Instance 指向一个已销毁的对象」。
///   ② 切场景的瞬间会出现「新旧两个实例同时存在」，所以清理前必须判断「清的是不是自己」，
///      否则旧对象晚一步销毁，会把新实例的引用一起清掉。
/// </summary>
public class SingleMono<T> : MonoBehaviour where T : SingleMono<T>
{
    public static T Instance;

    protected virtual void Awake()
    {
        // 同时存在两个是正常的（切场景时旧对象还没销毁），让最新的接管，不刷红字
        if (Instance != null && Instance != this)
        {
            Debug.Log("[单例] " + name + " 接管 " + typeof(T).Name + "（上一个是场景切换时尚未销毁的旧对象）");
        }

        Instance = (T)this;
    }

    protected virtual void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }
}
