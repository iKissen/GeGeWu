using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text;
using DesktopGrids;

// 日历内容：农历节日、二十四节气、国家纪念日、人物诞辰、西方节日
class CalEvent
{
    public string Name = "";
    public string Type = "";       // 传统 / 节气 / 纪念 / 人物 / 西方
    public string Desc = "";       // 客观说明
    public string Advice = "";     // 衣食住行提示
    public string Glyph = "日";
    public Color Color = Color.FromArgb(178, 58, 46);
    public bool Major;             // 重要（红点更醒目）
}

class HistoryItem
{
    public int Year;
    public string Text = "";
}

static class CalendarData
{
    static readonly Dictionary<string, CalEvent> Fixed = new Dictionary<string, CalEvent>();
    static readonly Dictionary<string, CalEvent> Lunar = new Dictionary<string, CalEvent>();
    static readonly Dictionary<string, CalEvent> Term = new Dictionary<string, CalEvent>();
    static readonly ChineseLunisolarCalendar LC = new ChineseLunisolarCalendar();
    static readonly string[] TermNames = {
        "小寒","大寒","立春","雨水","惊蛰","春分","清明","谷雨","立夏","小满","芒种","夏至",
        "小暑","大暑","立秋","处暑","白露","秋分","寒露","霜降","立冬","小雪","大雪","冬至"
    };
    // 21 世纪节气系数（2000-2099），近似到日
    static readonly double[] C21 = {
        5.4055,20.12,3.87,18.73,5.63,20.646,4.81,20.1,5.52,21.04,5.678,21.37,
        7.108,22.83,7.5,23.13,7.646,23.042,8.318,23.438,7.438,22.36,7.18,21.94
    };
    static readonly double[] C20 = {
        6.11,20.84,4.6295,19.4599,6.3826,21.4155,5.59,20.888,6.318,21.86,6.5,22.20,
        7.928,23.65,8.35,23.95,8.44,23.822,9.098,24.218,8.218,23.08,7.9,22.60
    };

    static CalendarData()
    {
        AddFixed(1, 1, "元旦", "纪念", "公历新年第一天，世界多数国家通行的岁首。", "假期出行注意错峰，冬季注意保暖。", "元", 178, 58, 46, true);
        AddFixed(2, 14, "情人节", "西方", "源自西方的浪漫节日，人们以鲜花、巧克力表达爱意。", "理性消费，注意饮食适量。", "心", 214, 51, 108, false);
        AddFixed(3, 5, "学雷锋纪念日", "纪念", "1963 年起号召学习雷锋，倡导助人为乐、志愿服务。", "适合参与公益活动。", "锋", 196, 90, 40, false);
        AddFixed(3, 5, "周恩来诞辰", "人物", "周恩来（1898—1976），新中国首任总理，杰出的政治家与外交家。", "可了解其生平与外交事迹。", "周", 80, 96, 150, false);
        AddFixed(3, 8, "国际妇女节", "纪念", "致敬女性在社会、经济与文化领域的贡献。", "关注身边女性，表达尊重。", "她", 214, 82, 130, false);
        AddFixed(3, 12, "植树节", "纪念", "倡导植树造林、爱护生态。", "适合郊外植树或养护绿植。", "树", 60, 140, 80, false);
        AddFixed(3, 14, "爱因斯坦诞辰", "人物", "阿尔伯特·爱因斯坦（1879—1955），提出相对论，1921 年诺贝尔物理学奖得主。", "可读一本科普读物。", "E", 70, 100, 160, false);
        AddFixed(3, 15, "国际消费者权益日", "纪念", "关注消费公平与消费者权益保护。", "保留消费凭证，理性维权。", "权", 60, 130, 120, false);
        AddFixed(4, 1, "愚人节", "西方", "源自西方的玩笑节日，注意玩笑分寸与场合。", "玩笑有度，避免影响他人。", "戏", 150, 110, 60, false);
        AddFixed(4, 15, "达·芬奇诞辰", "人物", "列奥纳多·达·芬奇（1452—1519），文艺复兴时期艺术家、科学家与工程师。", "可欣赏《蒙娜丽莎》等作品。", "达", 140, 110, 60, false);
        AddFixed(4, 22, "世界地球日", "纪念", "倡导保护地球环境与可持续发展。", "低碳出行，减少一次性用品。", "地", 60, 140, 110, false);
        AddFixed(4, 23, "世界读书日", "纪念", "鼓励阅读与版权保护；也是莎士比亚诞辰与逝世纪念日。", "适合读一本书或逛书店。", "书", 90, 100, 150, false);
        AddFixed(5, 1, "劳动节", "纪念", "致敬劳动者，法定假日。", "出行注意安全与错峰。", "劳", 190, 70, 50, true);
        AddFixed(5, 4, "青年节", "纪念", "纪念五四运动，弘扬青年精神。", "适合参与学习与志愿活动。", "青", 60, 130, 140, false);
        AddFixed(5, 12, "国际护士节", "纪念", "致敬护理工作者。", "向身边的医护表达感谢。", "护", 90, 150, 160, false);
        AddFixed(6, 1, "儿童节", "纪念", "国际儿童节，关注儿童成长与权益。", "陪伴孩子，注意户外防晒。", "童", 230, 140, 50, false);
        AddFixed(6, 5, "世界环境日", "纪念", "倡导环境保护与绿色生活。", "减少浪费，注意垃圾分类。", "环", 60, 150, 100, false);
        AddFixed(7, 1, "建党节", "纪念", "中国共产党成立于 1921 年 7 月，7 月 1 日为建党纪念日。", "可参观党史展览。", "党", 190, 60, 50, true);
        AddFixed(7, 7, "七七事变纪念", "纪念", "1937 年 7 月 7 日卢沟桥事变，中国全民族抗战由此开始。", "铭记历史，珍爱和平。", "七", 150, 60, 50, true);
        AddFixed(8, 1, "建军节", "纪念", "1927 年 8 月 1 日南昌起义，中国人民解放军建军纪念日。", "向军人军属致敬。", "军", 70, 110, 70, true);
        AddFixed(9, 3, "抗战胜利纪念日", "纪念", "1945 年 9 月 2 日日本签署投降书，9 月 3 日定为中国人民抗日战争胜利纪念日。", "铭记历史、缅怀先烈、珍爱和平。", "胜", 170, 60, 50, true);
        AddFixed(9, 7, "袁隆平诞辰", "人物", "袁隆平（1930—2021），杂交水稻育种专家，致力解决粮食问题。", "珍惜粮食，反对浪费。", "稻", 90, 140, 70, false);
        AddFixed(9, 10, "教师节", "纪念", "致敬教师，弘扬尊师重教。", "向老师表达问候。", "师", 100, 120, 170, false);
        AddFixed(9, 18, "九一八事变纪念", "纪念", "1931 年 9 月 18 日九一八事变爆发，东北沦陷，是中国人民抗日战争的起点之一。", "铭记历史，警钟长鸣。", "九", 150, 60, 50, true);
        AddFixed(9, 25, "鲁迅诞辰", "人物", "鲁迅（1881—1936），中国现代文学家、思想家，代表作《呐喊》《彷徨》。", "可读《故乡》《阿Q正传》。", "鲁", 90, 80, 70, false);
        AddFixed(9, 28, "孔子诞辰", "人物", "孔子（前551—前479），儒家学派创始人，思想家、教育家。", "可读《论语》选段。", "孔", 120, 90, 60, false);
        AddFixed(9, 30, "烈士纪念日", "纪念", "向为国家独立、民族解放和人民幸福牺牲的烈士致敬。", "可参与纪念活动或默哀。", "烈", 160, 60, 50, true);
        AddFixed(10, 1, "国庆节", "纪念", "1949 年 10 月 1 日中华人民共和国成立，法定假日。", "出行注意错峰与安全。", "国", 190, 50, 45, true);
        AddFixed(10, 21, "诺贝尔诞辰", "人物", "阿尔弗雷德·诺贝尔（1833—1896），发明家，诺贝尔奖创立者。", "可关注当年诺奖成果。", "N", 90, 100, 150, false);
        AddFixed(10, 31, "万圣夜", "西方", "源自西方的节日前夜，常见南瓜灯与装扮活动。", "参与活动注意安全与分寸。", "瓜", 220, 130, 50, false);
        AddFixed(11, 7, "居里夫人诞辰", "人物", "玛丽·居里（1867—1934），物理学家、化学家，两获诺贝尔奖。", "可了解放射性研究史。", "居", 90, 110, 150, false);
        AddFixed(11, 12, "孙中山诞辰", "人物", "孙中山（1866—1925），民主革命先行者，领导辛亥革命。", "可参观相关纪念馆。", "孙", 100, 90, 140, false);
        AddFixed(11, 12, "华罗庚诞辰", "人物", "华罗庚（1910—1985），数学家，在数论与运筹学领域贡献卓著。", "可读数学科普。", "华", 90, 120, 150, false);
        AddFixed(12, 4, "国家宪法日", "纪念", "全国人大常委会设立，弘扬宪法精神。", "可了解宪法基本知识。", "宪", 100, 80, 140, false);
        AddFixed(12, 11, "钱学森诞辰", "人物", "钱学森（1911—2009），空气动力学家，中国航天事业奠基人之一。", "可了解中国航天历程。", "钱", 80, 110, 160, false);
        AddFixed(12, 13, "南京大屠杀死难者国家公祭日", "纪念", "1937 年 12 月 13 日日军攻占南京后发生大规模屠杀。2014 年起以 12 月 13 日为国家公祭日，悼念遇难同胞。", "可参与公祭或默哀，铭记历史、珍爱和平。", "祭", 140, 50, 50, true);
        AddFixed(12, 16, "贝多芬诞辰", "人物", "路德维希·凡·贝多芬（1770—1827），作曲家，代表作《命运交响曲》。", "可听一场古典音乐会。", "贝", 120, 90, 60, false);
        AddFixed(12, 20, "澳门回归纪念日", "纪念", "1999 年 12 月 20 日澳门回归祖国。", "可了解澳门历史文化。", "澳", 70, 140, 120, false);
        AddFixed(12, 25, "圣诞节", "西方", "基督教文化中的重要节日，现已成为多地商业与家庭节日。", "理性消费，注意用火用电安全。", "诞", 60, 130, 80, false);
        AddFixed(12, 26, "毛泽东诞辰", "人物", "毛泽东（1893—1976），新中国主要缔造者之一。", "可了解近现代史。", "毛", 170, 60, 50, false);
        AddFixed(1, 4, "牛顿诞辰", "人物", "艾萨克·牛顿（1643—1727），提出运动定律与万有引力定律。", "可读物理科普。", "N", 80, 100, 150, false);
        AddFixed(1, 8, "霍金诞辰", "人物", "斯蒂芬·霍金（1942—2018），理论物理学家，研究黑洞与宇宙学。", "可看《时间简史》。", "H", 80, 100, 150, false);
        AddFixed(1, 27, "莫扎特诞辰", "人物", "沃尔夫冈·阿马德乌斯·莫扎特（1756—1791），古典主义作曲家。", "可听《小夜曲》。", "莫", 120, 90, 60, false);
        AddFixed(2, 11, "爱迪生诞辰", "人物", "托马斯·爱迪生（1847—1931），发明家，改进电灯与电力系统。", "可了解发明史。", "灯", 190, 150, 60, false);
        AddFixed(2, 12, "达尔文诞辰", "人物", "查尔斯·达尔文（1809—1882），提出生物进化论，著《物种起源》。", "可读进化论科普。", "D", 90, 130, 90, false);
        AddFixed(2, 15, "伽利略诞辰", "人物", "伽利略·伽利雷（1564—1642），天文学家、物理学家，改进望远镜观测天体。", "可观测月面与木星卫星。", "伽", 90, 110, 160, false);
        AddFixed(2, 19, "哥白尼诞辰", "人物", "尼古拉·哥白尼（1473—1543），提出日心说模型。", "可了解天文学革命。", "哥", 90, 110, 160, false);
        AddFixed(6, 23, "图灵诞辰", "人物", "艾伦·图灵（1912—1954），计算机科学与人工智能先驱。", "可了解计算理论。", "T", 70, 110, 150, false);
        AddFixed(7, 10, "特斯拉诞辰", "人物", "尼古拉·特斯拉（1856—1943），发明家，交流电系统重要贡献者。", "可了解电力发展史。", "特", 80, 110, 160, false);

        AddLunar(1, 1, "春节", "传统", "农历新年，团圆、守岁、拜年，是华人最重要的传统节日。", "走亲访友注意保暖与饮食节制。", "春", 190, 60, 50, true);
        AddLunar(1, 15, "元宵节", "传统", "正月十五，赏灯、猜谜、吃元宵，春节庆祝的收尾。", "汤圆适量，夜间出行注意安全。", "宵", 210, 120, 60, true);
        AddLunar(2, 2, "龙抬头", "传统", "农历二月初二，民间有剃头、吃龙食的习俗。", "春季注意防风保暖。", "龙", 80, 130, 120, false);
        AddLunar(5, 5, "端午节", "传统", "纪念屈原，赛龙舟、吃粽子、挂艾草。", "粽子适量，注意肠胃。", "粽", 60, 130, 90, true);
        AddLunar(7, 7, "七夕", "传统", "牛郎织女传说相关，民间乞巧、祈福。", "夜间活动注意防蚊。", "夕", 180, 90, 140, false);
        AddLunar(7, 15, "中元节", "传统", "民间祭祀先人的传统节日。", "文明祭祀，注意用火安全。", "中", 100, 100, 130, false);
        AddLunar(8, 15, "中秋节", "传统", "八月十五，赏月、吃月饼、家人团聚。", "月饼适量，夜间赏月注意保暖。", "月", 200, 120, 60, true);
        AddLunar(9, 9, "重阳节", "传统", "九月初九，登高、赏菊、敬老。", "登高注意安全，秋燥多喝水。", "重", 190, 130, 60, false);
        AddLunar(12, 8, "腊八节", "传统", "腊月初八，熬腊八粥，年味渐浓。", "冬季注意保暖与饮食温热。", "腊", 150, 100, 60, false);
        AddLunar(12, 23, "小年", "传统", "腊月二十三（部分南方地区为二十四），祭灶、扫尘、备年货。", "大扫除注意登高安全。", "小", 180, 90, 60, false);

        AddTerm("小寒", "天气渐寒，尚未到最冷。", "注意保暖，饮食可适当温补。", "寒");
        AddTerm("大寒", "一年中最冷的时段之一。", "防寒防冻，减少清晨户外活动。", "寒");
        AddTerm("立春", "春季开始，气温回升但仍有反复。", "春捂秋冻，注意增减衣物。", "春");
        AddTerm("雨水", "降水增多，空气湿度上升。", "出门带伞，注意关节保暖。", "雨");
        AddTerm("惊蛰", "春雷始鸣，万物复苏。", "花粉增多，过敏人群注意防护。", "蛰");
        AddTerm("春分", "昼夜平分，气候温和。", "适合踏青，注意防晒。", "分");
        AddTerm("清明", "气清景明，草木繁茂；也是祭祖扫墓的日子。", "文明祭扫，注意防火。", "明");
        AddTerm("谷雨", "雨生百谷，降水明显增加。", "湿气重，注意通风与饮食清淡。", "谷");
        AddTerm("立夏", "夏季开始，气温升高。", "注意补水，午间避免暴晒。", "夏");
        AddTerm("小满", "夏熟作物籽粒开始饱满。", "闷热渐多，注意防暑降温。", "满");
        AddTerm("芒种", "有芒作物成熟，农事繁忙。", "高温多雨，注意饮食卫生。", "芒");
        AddTerm("夏至", "白昼最长，随后进入伏天。", "防暑防晒，避免长时间户外。", "至");
        AddTerm("小暑", "天气开始炎热。", "多喝水，注意室内通风。", "暑");
        AddTerm("大暑", "一年中最热的时段。", "减少正午外出，防中暑。", "暑");
        AddTerm("立秋", "秋季开始，暑热未消。", "昼夜温差增大，注意添衣。", "秋");
        AddTerm("处暑", "暑气渐退，天气转凉。", "早晚温差大，注意保暖。", "处");
        AddTerm("白露", "昼夜温差明显，露水凝结。", "注意足部保暖，饮食润燥。", "露");
        AddTerm("秋分", "昼夜平分，秋高气爽。", "适合户外活动，注意补水。", "分");
        AddTerm("寒露", "气温下降，露水更凉。", "及时添衣，注意呼吸道防护。", "露");
        AddTerm("霜降", "开始出现霜冻，秋末冬初。", "注意保暖，心脑血管人群留意温差。", "霜");
        AddTerm("立冬", "冬季开始，进补习俗。", "适度进补，注意室内加湿。", "冬");
        AddTerm("小雪", "开始降雪，天气寒冷。", "路面湿滑，出行注意防滑。", "雪");
        AddTerm("大雪", "降雪增多，气温继续下降。", "防寒保暖，注意用电安全。", "雪");
        AddTerm("冬至", "白昼最短，民间有吃饺子/汤圆的习俗。", "注意保暖，饮食温热。", "冬");

        // 除夕：农历十二月最后一天，运行时按农历月长判断
        CalEvent eve = new CalEvent();
        eve.Name = "除夕"; eve.Type = "传统";
        eve.Desc = "农历一年的最后一天，贴春联、吃年夜饭、守岁。";
        eve.Advice = "年夜饭适量，注意用火用电与出行安全。";
        eve.Glyph = "夕"; eve.Color = Color.FromArgb(190, 60, 50); eve.Major = true;
        EveEvent = eve;
        InitHistory();
    }

    // ---------------- 历史上的今天 ----------------
    static readonly Dictionary<string, HistoryItem[]> Hist = new Dictionary<string, HistoryItem[]>();

    static void H(int m, int d, params object[] items)
    {
        List<HistoryItem> list = new List<HistoryItem>();
        for (int i = 0; i + 1 < items.Length; i += 2)
        {
            HistoryItem it = new HistoryItem();
            it.Year = (int)items[i];
            it.Text = (string)items[i + 1];
            list.Add(it);
        }
        Hist[m + "-" + d] = list.ToArray();
    }

    static void InitHistory()
    {
        H(1, 1, 1912, "中华民国成立", 1999, "欧元正式启用", 1863, "林肯《解放黑人奴隶宣言》生效");
        H(1, 4, 1643, "牛顿出生", 1948, "缅甸独立");
        H(1, 8, 1942, "霍金出生", 1976, "周恩来逝世");
        H(1, 27, 1756, "莫扎特出生", 1945, "奥斯维辛集中营解放");
        H(2, 11, 1990, "曼德拉获释", 1847, "爱迪生出生");
        H(2, 12, 1809, "达尔文出生", 1809, "林肯出生", 1912, "清帝退位");
        H(2, 19, 1473, "哥白尼出生", 1945, "硫磺岛战役开始");
        H(3, 5, 1946, "丘吉尔发表“铁幕”演说", 1898, "周恩来出生");
        H(3, 8, 1911, "首个国际妇女节", 1917, "俄国二月革命");
        H(3, 12, 1925, "孙中山逝世", 1930, "甘地开始“食盐长征”");
        H(3, 14, 1879, "爱因斯坦出生", 2018, "霍金逝世");
        H(3, 15, -44, "凯撒遇刺", 1985, "首个 .com 域名注册");
        H(3, 18, 1871, "巴黎公社成立");
        H(4, 1, 1976, "苹果公司成立");
        H(4, 12, 1961, "加加林进入太空", 1981, "哥伦比亚号首飞");
        H(4, 15, 1452, "达·芬奇出生", 1912, "泰坦尼克号沉没");
        H(4, 18, 1955, "万隆会议召开", 1906, "旧金山大地震");
        H(4, 23, 1564, "莎士比亚出生", 1616, "莎士比亚与塞万提斯逝世", 1995, "世界读书日设立");
        H(5, 1, 1886, "芝加哥工人大罢工", 1889, "第二国际成立");
        H(5, 4, 1919, "五四运动爆发");
        H(5, 8, 1945, "欧洲胜利日", 1828, "杜南出生（红十字运动创始人）");
        H(5, 12, 2008, "汶川地震", 1820, "南丁格尔出生");
        H(5, 29, 1953, "人类首次登顶珠穆朗玛峰");
        H(6, 5, 1972, "联合国人类环境会议开幕");
        H(6, 6, 1944, "诺曼底登陆");
        H(6, 23, 1912, "图灵出生", 1894, "国际奥委会成立");
        H(6, 28, 1914, "萨拉热窝事件", 1919, "《凡尔赛条约》签署");
        H(7, 1, 1921, "中国共产党成立", 1997, "香港回归");
        H(7, 4, 1776, "美国《独立宣言》通过");
        H(7, 7, 1937, "卢沟桥事变");
        H(7, 10, 1856, "特斯拉出生", 1940, "不列颠空战开始");
        H(7, 14, 1789, "法国大革命爆发");
        H(7, 20, 1969, "阿波罗 11 号登月");
        H(8, 1, 1927, "南昌起义");
        H(8, 6, 1945, "广岛原子弹爆炸", 1991, "万维网向公众开放");
        H(8, 15, 1945, "日本宣布无条件投降", 1947, "印度独立");
        H(8, 22, 1904, "邓小平出生");
        H(8, 28, 1963, "马丁·路德·金发表《我有一个梦想》演讲");
        H(9, 2, 1945, "日本签署投降书");
        H(9, 3, 1945, "中国人民抗日战争胜利纪念日");
        H(9, 7, 1930, "袁隆平出生", 1901, "《辛丑条约》签订");
        H(9, 11, 2001, "美国“9·11”事件");
        H(9, 18, 1931, "九一八事变");
        H(9, 25, 1881, "鲁迅出生");
        H(9, 28, -551, "孔子诞辰（传统纪念日）");
        H(10, 1, 1949, "中华人民共和国成立");
        H(10, 10, 1911, "武昌起义");
        H(10, 21, 1833, "诺贝尔出生", 1879, "爱迪生白炽灯实验成功");
        H(10, 24, 1945, "联合国成立");
        H(10, 25, 1950, "中国人民志愿军出国作战", 1971, "中国恢复联合国合法席位");
        H(11, 7, 1867, "居里夫人出生", 1917, "俄国十月革命");
        H(11, 9, 1989, "柏林墙开放");
        H(11, 11, 1918, "第一次世界大战停战");
        H(11, 12, 1866, "孙中山出生", 1910, "华罗庚出生");
        H(12, 4, 1982, "现行《宪法》通过", 2014, "首个国家宪法日");
        H(12, 7, 1941, "珍珠港事件");
        H(12, 9, 1935, "一二·九运动");
        H(12, 10, 1948, "联合国通过《世界人权宣言》");
        H(12, 11, 1911, "钱学森出生", 1936, "英国国王爱德华八世退位");
        H(12, 13, 1937, "南京大屠杀", 2014, "首个南京大屠杀死难者国家公祭日");
        H(12, 16, 1770, "贝多芬出生", 1773, "波士顿倾茶事件");
        H(12, 20, 1999, "澳门回归");
        H(12, 25, 800, "查理曼加冕", 1991, "戈尔巴乔夫辞职");
        H(12, 26, 1893, "毛泽东出生", 1991, "苏联解体", 2004, "印度洋海啸");
    }

    public static List<HistoryItem> HistoryOf(DateTime d)
    {
        HistoryItem[] arr;
        if (Hist.TryGetValue(d.Month + "-" + d.Day, out arr))
            return new List<HistoryItem>(arr);
        return new List<HistoryItem>();
    }

    public static CalEvent EveEvent;

    static void AddFixed(int m, int d, string name, string type, string desc, string advice, string glyph, int r, int g, int b, bool major)
    {
        CalEvent e = new CalEvent();
        e.Name = name; e.Type = type; e.Desc = desc; e.Advice = advice; e.Glyph = glyph;
        e.Color = Color.FromArgb(r, g, b); e.Major = major;
        Fixed[m + "-" + d] = e;
    }

    static void AddLunar(int m, int d, string name, string type, string desc, string advice, string glyph, int r, int g, int b, bool major)
    {
        CalEvent e = new CalEvent();
        e.Name = name; e.Type = type; e.Desc = desc; e.Advice = advice; e.Glyph = glyph;
        e.Color = Color.FromArgb(r, g, b); e.Major = major;
        Lunar[m + "-" + d] = e;
    }

    static void AddTerm(string name, string desc, string advice, string glyph)
    {
        CalEvent e = new CalEvent();
        e.Name = name; e.Type = "节气"; e.Desc = desc; e.Advice = advice; e.Glyph = glyph;
        e.Color = Color.FromArgb(74, 126, 110); e.Major = false;
        Term[name] = e;
    }

    // 某天的节气（近似算法，1900-2099）
    public static string TermOf(DateTime d)
    {
        int y = d.Year, yy = y % 100;
        double[] C = y >= 2000 ? C21 : C20;
        for (int i = 0; i < 24; i++)
        {
            int month = i / 2 + 1;
            if (month != d.Month) continue;
            int day = (int)(yy * 0.2422 + C[i]) - yy / 4;
            if (day == d.Day) return TermNames[i];
        }
        return "";
    }

    static bool LunarOf(DateTime d, out int month, out int day)
    {
        month = 0; day = 0;
        try
        {
            if (d < LC.MinSupportedDateTime || d > LC.MaxSupportedDateTime) return false;
            int lm = LC.GetLeapMonth(d.Year);
            int m = LC.GetMonth(d);
            bool isLeap = lm > 0 && m == lm;
            month = (lm > 0 && m >= lm) ? m - 1 : m;
            day = LC.GetDayOfMonth(d);
            return !isLeap;
        }
        catch { return false; }
    }

    static bool IsLunarEve(DateTime d)
    {
        int m, day;
        if (!LunarOf(d, out m, out day)) return false;
        if (m != 12) return false;
        try
        {
            int lm = LC.GetLeapMonth(d.Year);
            int monthIndex = 12 + (lm > 0 && lm <= 12 ? 1 : 0);
            int days = LC.GetDaysInMonth(d.Year, monthIndex);
            return day == days;
        }
        catch { return false; }
    }

    public static List<CalEvent> ForDate(DateTime d)
    {
        List<CalEvent> list = new List<CalEvent>();
        CalEvent e;
        if (Fixed.TryGetValue(d.Month + "-" + d.Day, out e)) list.Add(e);

        int lm, ld;
        if (LunarOf(d, out lm, out ld) && Lunar.TryGetValue(lm + "-" + ld, out e)) list.Add(e);
        if (IsLunarEve(d)) list.Add(EveEvent);

        string tn = TermOf(d);
        if (tn.Length > 0 && Term.TryGetValue(tn, out e)) list.Add(e);

        // 母亲节：5 月第 2 个周日；父亲节：6 月第 3 个周日；感恩节：11 月第 4 个周四
        if (d.Month == 5 && d.DayOfWeek == DayOfWeek.Sunday && (d.Day - 1) / 7 == 1)
            list.Add(MakeWeekday("母亲节", "西方", "五月第二个星期日，感谢母亲的付出。", "陪伴家人，注意出行安全。", "母", 210, 90, 130));
        if (d.Month == 6 && d.DayOfWeek == DayOfWeek.Sunday && (d.Day - 1) / 7 == 2)
            list.Add(MakeWeekday("父亲节", "西方", "六月第三个星期日，感谢父亲的付出。", "陪伴家人，注意饮食健康。", "父", 80, 110, 160));
        if (d.Month == 11 && d.DayOfWeek == DayOfWeek.Thursday && (d.Day - 1) / 7 == 3)
            list.Add(MakeWeekday("感恩节", "西方", "源自北美的感恩节日，家人团聚、表达感谢。", "聚餐注意饮食适量。", "恩", 190, 130, 60));

        return list;
    }

    static CalEvent MakeWeekday(string name, string type, string desc, string advice, string glyph, int r, int g, int b)
    {
        CalEvent e = new CalEvent();
        e.Name = name; e.Type = type; e.Desc = desc; e.Advice = advice; e.Glyph = glyph;
        e.Color = Color.FromArgb(r, g, b);
        return e;
    }

    // 当月所有有内容的日子（给挂历画标记）
    public static HashSet<DateTime> MonthMarks(int year, int month)
    {
        HashSet<DateTime> set = new HashSet<DateTime>();
        int days = DateTime.DaysInMonth(year, month);
        for (int i = 1; i <= days; i++)
        {
            DateTime d = new DateTime(year, month, i);
            if (ForDate(d).Count > 0) set.Add(d);
        }
        return set;
    }

    // 天气 + 节日给出的衣食住行提示
    public static string WeatherNow()
    {
        StringBuilder sb = new StringBuilder();
        try
        {
            CsWeatherInfo w = CsWeather.Current;
            if (w != null && !string.IsNullOrEmpty(w.Temp))
            {
                sb.Append("今日 ").Append(w.Temp).Append(" ").Append(w.Text ?? "").Append("。");
                int t;
                string digits = new string(w.Temp.ToCharArray());
                digits = System.Text.RegularExpressions.Regex.Replace(digits, "[^0-9-]", "");
                if (int.TryParse(digits, out t))
                {
                    if (t >= 30) sb.Append("注意防暑降温、及时补水。");
                    else if (t >= 24) sb.Append("穿着轻薄透气，避免正午暴晒。");
                    else if (t >= 15) sb.Append("气温舒适，早晚可备一件外套。");
                    else if (t >= 5) sb.Append("天气偏凉，注意添衣保暖。");
                    else sb.Append("天气寒冷，注意防寒防冻。");
                }
                string txt = w.Text ?? "";
                if (txt.Contains("雨")) sb.Append("出门带伞，路面湿滑注意安全。");
                if (txt.Contains("雪")) sb.Append("注意防滑，减少清晨出行。");
                if (txt.Contains("霾") || txt.Contains("雾")) sb.Append("能见度低，出行注意交通安全。");
            }
        }
        catch { }
        return sb.ToString();
    }

    public static string WeatherAdvice(CalEvent e)
    {
        string w = WeatherNow();
        if (w.Length > 0) return w;
        return "今日暂无天气数据；注意适时增减衣物、出行安全。";
    }
}