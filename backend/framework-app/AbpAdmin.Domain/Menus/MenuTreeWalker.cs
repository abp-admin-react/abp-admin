using System;
using System.Collections.Generic;

namespace AbpAdmin.Menus;

public static class MenuTreeWalker
{
    public static List<Menu>? AncestorChainOf(
        IReadOnlyDictionary<Guid, Menu> byId,
        Guid startId,
        bool includeSelf = false)
    {
        if (!byId.TryGetValue(startId, out var start))
        {
            return null;
        }

        var chain = new List<Menu>();
        if (includeSelf)
        {
            chain.Add(start);
        }

        var cursor = start.ParentId;
        var guard = 0;
        while (cursor != null && guard++ < MenuConsts.MaxTreeDepth)
        {
            if (!byId.TryGetValue(cursor.Value, out var ancestor))
            {
                return null;
            }

            chain.Add(ancestor);
            cursor = ancestor.ParentId;
        }

        return cursor == null ? chain : null;
    }
}
