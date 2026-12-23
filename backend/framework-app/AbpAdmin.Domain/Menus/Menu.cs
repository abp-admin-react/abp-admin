using System;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.Menus;

public class Menu : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    private const string AnyPermissionNamesProperty = "AnyPermissionNames";
    private const string ButtonNamesProperty = "ButtonPermissionNames";

    public string? GetTemplateKey() => this.GetProperty<string>("TemplateKey");

    internal int GetTemplateVersion() => this.GetProperty<int>("TemplateVersion");

    public bool IsHostOnlyTemplate() => this.GetProperty<bool>("TemplateHostOnly");

    internal void SetTemplate(string key, int version, bool hostOnly)
    {
        this.SetProperty("TemplateKey", key);
        this.SetProperty("TemplateVersion", version);
        this.SetProperty("TemplateHostOnly", hostOnly);
    }

    [NotMapped]
    public string[] AnyPermissionNames => GetAnyPermissionNames();

    public string[] GetAnyPermissionNames()
    {
        var value = this.GetProperty<string?>(AnyPermissionNamesProperty);
        return string.IsNullOrEmpty(value) ? [] : JsonSerializer.Deserialize<string[]>(value) ?? [];
    }

    public void SetAnyPermissionNames(string[] names)
    {
        this.SetProperty(AnyPermissionNamesProperty, JsonSerializer.Serialize(names));
    }

    /// <summary>未定制的页面随模块更新。已定制的页面按保存的顺序与当前可用权限取交集。</summary>
    public string[]? GetButtonNames()
    {
        var value = this.GetProperty<string?>(ButtonNamesProperty);
        return string.IsNullOrEmpty(value) ? null : JsonSerializer.Deserialize<string[]>(value);
    }

    public void SetButtonNames(string[]? names)
    {
        if (names == null) ExtraProperties.Remove(ButtonNamesProperty);
        else this.SetProperty(ButtonNamesProperty, JsonSerializer.Serialize(names));
    }

    public virtual Guid? TenantId { get; protected set; }

    public virtual Guid? ParentId { get; protected set; }

    public virtual MenuTypeEnum Type { get; protected set; }

    public virtual string Title { get; protected set; } = default!;

    public virtual string? Name { get; protected set; }

    public virtual string? Path { get; protected set; }

    public virtual string? Icon { get; protected set; }

    public virtual int OrderNo { get; protected set; }

    public virtual bool IsHide { get; protected set; }

    public virtual bool IsEnabled { get; protected set; }

    public virtual string? PermissionName { get; protected set; }

    public virtual string? Remark { get; set; }

    protected Menu()
    {
    }

    public Menu(
        Guid id,
        Guid? tenantId,
        Guid? parentId,
        MenuTypeEnum type,
        string title,
        string? name = null,
        string? path = null,
        string? icon = null,
        int orderNo = MenuConsts.DefaultOrderNo,
        bool isHide = false,
        bool isEnabled = true,
        string? permissionName = null)
        : base(id)
    {
        TenantId = tenantId;
        ParentId = parentId;
        Type = type;
        Title = Check.NotNullOrWhiteSpace(title, nameof(title), MenuConsts.MaxTitleLength);
        SetName(name);
        SetPath(path);
        SetIcon(icon);
        SetPermissionName(permissionName);
        OrderNo = orderNo;
        IsHide = isHide;
        IsEnabled = isEnabled;
    }

    public virtual void SetParent(Guid? parentId)
    {
        ParentId = parentId;
    }

    public virtual void SetType(MenuTypeEnum type)
    {
        if (type != Type) SetButtonNames(null);
        Type = type;
    }

    public virtual void SetTitle(string title)
    {
        Title = Check.NotNullOrWhiteSpace(title, nameof(title), MenuConsts.MaxTitleLength);
    }

    public virtual void SetName(string? name)
    {
        Name = name is null
            ? null
            : Check.NotNullOrWhiteSpace(name, nameof(name), MenuConsts.MaxNameLength);
    }

    public virtual void SetPath(string? path)
    {
        if (!MenuTemplateDefinition.SamePage(Path, path)) SetButtonNames(null);
        Path = string.IsNullOrWhiteSpace(path)
            ? null
            : Check.NotNullOrWhiteSpace(path, nameof(path), MenuConsts.MaxPathLength);
    }

    public virtual void SetIcon(string? icon)
    {
        Icon = string.IsNullOrWhiteSpace(icon)
            ? null
            : Check.NotNullOrWhiteSpace(icon, nameof(icon), MenuConsts.MaxIconLength);
    }

    public virtual void SetOrderNo(int orderNo)
    {
        OrderNo = orderNo;
    }

    public virtual void Hide()
    {
        IsHide = true;
    }

    public virtual void Show()
    {
        IsHide = false;
    }

    public virtual void SetVisible(bool isVisible)
    {
        IsHide = !isVisible;
    }

    public virtual void Enable()
    {
        IsEnabled = true;
    }

    public virtual void Disable()
    {
        IsEnabled = false;
    }

    public virtual void SetEnabled(bool isEnabled)
    {
        IsEnabled = isEnabled;
    }

    public virtual void SetPermissionName(string? permissionName)
    {
        PermissionName = string.IsNullOrWhiteSpace(permissionName)
            ? null
            : Check.NotNullOrWhiteSpace(permissionName, nameof(permissionName), MenuConsts.MaxPermissionNameLength);
    }
}
