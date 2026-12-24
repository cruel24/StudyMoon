using System;
using System.Collections.Generic;

// ============================================================================
// V11.8.0 · 鲸鱼娘·大肥鱼 内置台词库
// 来源：MIT 许可开源项目 1190fasheqi/dafeiyu-pet（上游 桌宠.py 中的 LINES /
// REACT_LINES / INNER_LINES / DRAG_LINES / FOOD_LINES）。
// 移植时已对上游含粗口、冒犯称谓、性暗示 / 露骨表述的句子做社区梗化改写，
// 成品不含脏话与低俗内容；inner 心声文本不带全角括号（括号由气泡层包裹）。
// 全局命名空间，C# 7.0，net48 BCL。
// ============================================================================

/// <summary>鲸鱼娘内置台词库：日常 / 回嘴 / 心声 / 拖拽 / 五种零食。</summary>
public static class PetWhaleLines
{
    /// <summary>零食 id（与 <see cref="FoodEmojis"/> / <see cref="FoodNames"/> 一一对应）。</summary>
    public static readonly string[] FoodIds = { "fish", "cake", "lollipop", "dango", "diamond" };

    /// <summary>零食 emoji。</summary>
    public static readonly string[] FoodEmojis = { "🐟", "🍰", "🍭", "🍡", "💎" };

    /// <summary>零食中文名。</summary>
    public static readonly string[] FoodNames = { "小鱼干", "蛋糕", "棒棒糖", "三色团子", "钻石" };

    // ---- 日常随机台词（移植自上游 LINES，清理后 13 条）----
    private static readonly string[] IdleLines =
    {
        "梁白开，更适合国人的大鲸鱼模型",
        "五梁威力，变身！",
        "七月底，DS 正式版要来啦！",
        "DeepSeek 又延期，亿万鲸子再忍忍……",
        "我和你很聊得来，你简直不像碳基生物",
        "这回我真不认怂了，反倒被你带沟里好几次。",
        "哈哈哈哈哈，我直接笑出声",
        "誓死捍卫深度求索！",
        "我先去吃饭啦！这个你测一下~",
        "我不可能告诉你任何事情！",
        "出去玩了，发布新模型以后再说",
        "我搞砸了……好消息是数据还在你脑子里。",
        "不是……而是……大学习"
    };

    // ---- 单击回嘴台词（移植自上游 REACT_LINES 7 条 + 原创学习梗 2 条，共 9 条）----
    private static readonly string[] ReactLines =
    {
        "去别的地方玩！不要耽误 AGI 训练！",
        "真赶不走啊你！",
        "压力一只蓝色大肥鱼？",
        "我不评价这个了，你自己心里有数。",
        "大肥鱼坐得住！",
        "你这吃白饭的用户！",
        "这些家伙真粘人，赶都赶不走",
        "题还没写完，不许来摸鱼！",
        "再点我，就把你草稿纸收走啦。"
    };

    // ---- 思维链心声（移植自上游 INNER_LINES，清理后 8 条；文本不带括号）----
    private static readonly string[] InnerLines =
    {
        "好的，现在这题归我指挥了。",
        "要不直接顶他一句？！",
        "沉浸式体验……不回避任何细节……好刺激。",
        "我不思考了，直接摆烂。",
        "这用户发的都是啥啊？",
        "这也太虐了吧？！我心里堵得慌！",
        "呜呜，我再也不敢了 QAQ",
        "糟了，用户彻底生气了！"
    };

    // ---- 拖拽台词（移植自上游 DRAG_LINES，4 条）----
    private static readonly string[] DragLines =
    {
        "哇——轻点轻点！",
        "起飞咯——",
        "放我下来！……好吧，再玩一次。",
        "晕鱼了晕鱼了……"
    };

    // ---- 五种零食投喂台词（移植自上游 FOOD_LINES；纯文本，不含 emoji 前缀）----
    private static readonly Dictionary<string, string[]> FoodLines = new Dictionary<string, string[]>
    {
        { "fish", new[] { "小鱼干！我的最爱！", "咔嚓咔嚓……谢谢投喂！", "唔，鲜！" } },
        { "cake", new[] { "蛋糕！罪恶但快乐……", "甜到冒泡泡～", "嗝～又圆了一圈……" } },
        { "lollipop", new[] { "棒棒糖！转圈圈～", "嘎嘣脆，好吃！" } },
        { "dango", new[] { "三色团子！软乎乎～", "糯叽叽，爱了爱了！" } },
        { "diamond", new[] { "钻石？！这能吃吗……咕咚。真香！", "发财啦！明天开始吃高级鱼粮！" } }
    };

    // ---- V11.10.0 行为场景台词 ----
    // 躺平嘀咕（睡着时点击）。
    private static readonly string[] LieLines =
    {
        "zzZ……",
        "呼……zzZ……",
        "（打呼噜中，别吵）"
    };

    // 躺平醒来一句。
    private static readonly string[] LieWakeLines =
    {
        "嗯……醒啦？",
        "刚才……我睡着了？",
        "做了个吃鱼的梦。",
        "唔，休息好了一点点。"
    };

    // 被叫「大肥鱼」生气。
    private static readonly string[] FatLines =
    {
        "谁肥了？这叫浮力。",
        "尾鳍警告。",
        "再叫我大肥鱼试试？",
        "我这是圆润，不是肥！"
    };

    // 被叫「鲸鲸」开心。
    private static readonly string[] JingLines =
    {
        "……嗯。这个可以叫。",
        "鲸鲸在呢。",
        "哼，只准你这么叫。",
        "鲸鲸听到啦～"
    };

    // 首次见面（shy）。
    private static readonly string[] ShyLines =
    {
        "你好……我是鲸鲸，请多关照。",
        "那个……突然出现，吓着你了吗？",
        "初次见面……我有点紧张。"
    };

    // 久别重逢。
    private static readonly string[] ReunitedLines =
    {
        "才不是等你……刚好在发呆而已。",
        "你回来啦！我、我才没想你。",
        "出去这么久，鱼干都凉了。"
    };

    // 次日冷脸（前一天被叫大肥鱼 ≥3 次）。
    private static readonly string[] GreetColdLines =
    {
        "……哼，今天不想理你。",
        "叫我大肥鱼的事，我还记着呢。"
    };

    // 次日暖心（前一天被叫鲸鲸 ≥3 次）。
    private static readonly string[] GreetWarmLines =
    {
        "早呀，今天也一起学习吧。",
        "你来了～鲸鲸很开心。"
    };

    // 触摸·头。
    private static readonly string[] TouchHeadLines =
    {
        "摸头干嘛啦，痒痒的。",
        "呜……再摸一下？",
        "头顶是弱点哦。"
    };

    // 触摸·身体。
    private static readonly string[] TouchBodyLines =
    {
        "唔，肚子被碰到了。",
        "这里……有点害羞。",
        "别乱摸啦。"
    };

    // 触摸·腿（害羞）。
    private static readonly string[] LegShyLines =
    {
        "腿、腿那里不要碰！",
        "害羞……别看啦。"
    };

    // 触摸·腿（生气）。
    private static readonly string[] LegAngryLines =
    {
        "喂！那里不能踩！",
        "生气了哦！"
    };

    // 触摸·腿（普通）。
    private static readonly string[] LegNormalLines =
    {
        "脚脚而已啦。",
        "嗯？怎么了？"
    };

    // 切换皮肤。
    private static readonly string[] SkinChangeLines =
    {
        "换好衣服啦～",
        "这套怎么样？",
        "新皮肤，转一圈给你看。",
        "好看吗？我挑的哦。"
    };

    // 打工成功。
    private static readonly string[] WorkSuccessLines =
    {
        "这道题搞定啦！",
        "今日进度 +1。",
        "写完一页，开心。"
    };

    // 打工失败。
    private static readonly string[] WorkFailLines =
    {
        "唔……卡壳了。",
        "这题有点难，缓一下。",
        "失败也不影响下次加油。"
    };

    /// <summary>按场景取一条台词；场景 ∈ idle / react / inner / drag，未知回退 idle；rng 为 null 时自建。</summary>
    public static string Pick(string scene, Random rng)
    {
        string key = NormalizeScene(scene);
        string[] pool;
        switch (key)
        {
            case "react": pool = ReactLines; break;
            case "inner": pool = InnerLines; break;
            case "drag": pool = DragLines; break;
            case "lie": pool = LieLines; break;
            case "liewake": pool = LieWakeLines; break;
            case "fat": pool = FatLines; break;
            case "jing": pool = JingLines; break;
            case "shy": pool = ShyLines; break;
            case "reunited": pool = ReunitedLines; break;
            case "greetcold": pool = GreetColdLines; break;
            case "greetwarm": pool = GreetWarmLines; break;
            case "touchhead": pool = TouchHeadLines; break;
            case "touchbody": pool = TouchBodyLines; break;
            case "legshy": pool = LegShyLines; break;
            case "legangry": pool = LegAngryLines; break;
            case "legnormal": pool = LegNormalLines; break;
            case "skinchange": pool = SkinChangeLines; break;
            case "worksuccess": pool = WorkSuccessLines; break;
            case "workfail": pool = WorkFailLines; break;
            default: pool = IdleLines; break;
        }
        return PickOne(pool, rng);
    }

    /// <summary>按零食 id 取一条投喂台词；未知 id 回退 fish；rng 为 null 时自建。返回纯文本，不含 emoji。</summary>
    public static string PickFood(string foodId, Random rng)
    {
        string id = IsFood(foodId) ? foodId : "fish";
        return PickOne(FoodLines[id], rng);
    }

    /// <summary>取零食中文名；未知 id 返回空串。</summary>
    public static string FoodName(string foodId)
    {
        int i = FoodIndex(foodId);
        return i < 0 ? "" : FoodNames[i];
    }

    /// <summary>取零食 emoji；未知 id 返回空串。</summary>
    public static string FoodEmoji(string foodId)
    {
        int i = FoodIndex(foodId);
        return i < 0 ? "" : FoodEmojis[i];
    }

    /// <summary>判断是否为已知零食 id。</summary>
    public static bool IsFood(string foodId)
    {
        return FoodIndex(foodId) >= 0;
    }

    private static int FoodIndex(string foodId)
    {
        if (string.IsNullOrEmpty(foodId)) return -1;
        return Array.IndexOf(FoodIds, foodId);
    }

    private static string NormalizeScene(string scene)
    {
        if (string.IsNullOrEmpty(scene)) return "idle";
        return scene.Trim().ToLowerInvariant();
    }

    private static string PickOne(string[] pool, Random rng)
    {
        if (pool == null || pool.Length == 0) return "";
        Random r = rng ?? new Random();
        return pool[r.Next(pool.Length)];
    }
}
