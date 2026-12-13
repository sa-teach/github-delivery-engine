using System;
using System.Collections.Generic;
using System.Text;

namespace DeliveryEngine.Delivery
{
    public enum DeliveryMode
    {
        LocalCommit, // без флагов: коммит в новой локальной ветке
        Push,        // --push: base из origin, ветка пушится туда же
        PullRequest, // --pr: то же плюс PR, метки и auto-merge
    }
}
