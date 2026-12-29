using UnityEngine;
using UnityEngine.UI;


/// <summary>
/// 提示(次级)菜单
/// </summary>
public class RoleMenuUI : UIBase<RoleMenuUI>
{
    public Button btnYesOrClose;

    protected override void Awake()
    {
        base.Awake();
        btnYesOrClose.onClick.AddListener(() =>
        {
            Exit(() =>
            {
                MainMenuUI.Instance.Enter();
            });
        });
    }

    protected override void Start()
    {
        base.Start();
    }

    void Update()
    {
        
    }
}
