using UnityEngine;

/// <summary>
/// 纯 C# 单例基类（不挂 GameObject、不继承 MonoBehaviour）。
/// 用法：public class Foo : SingleTon&lt;Foo&gt;，外部用 Foo.Instance。
///
/// 适合「只存数据、只提供方法」的管理器，比如 WndManager。
/// 需要 transform / Update / 协程的，用 SingleMono&lt;T&gt;。
///
/// 注意：这里是懒创建——第一次访问 Instance 时才 new。
/// 所以「谁第一个访问」决定了它什么时候被创建，不要在构造函数里做依赖场景的事。
/// </summary>
public class SingleTon<T> where T : class, new()
{
    private static T instance;

    public static T Instance
    {
        get
        {
            if (instance == null) instance = new T();
            return instance;
        }
    }
}
