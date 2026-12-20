#!/usr/bin/env python3
"""Pattern drills that fill each chat course to 300 sentences.

Each course starts with 60 curated question/answer pairs (120 lines). The
remaining 180 lines are short substitution drills built from one pattern and
ten useful words. They are deliberately simple and repetitive: the learner
changes one slot at a time, which is the "增量但简单" part of the course.
"""
from pathlib import Path
import re


def _norm(text: str) -> str:
    return re.sub(r"[^a-z0-9 ]", "", text.lower()).strip()

BANKS = {
    "names": [
        ("Lily", "莉莉"), ("Tom", "汤姆"), ("Anna", "安娜"), ("Mike", "迈克"),
        ("Sarah", "萨拉"), ("David", "大卫"), ("Emma", "艾玛"), ("John", "约翰"),
        ("Lucy", "露西"), ("Peter", "彼得"),
    ],
    "times": [
        ("tomorrow", "明天"), ("tonight", "今晚"), ("next week", "下周"),
        ("on Monday", "周一"), ("at six", "六点"), ("later", "回头"),
        ("soon", "一会儿"), ("at the party", "派对上"), ("after class", "下课后"),
        ("next time", "下次"),
    ],
    "nice_times": [
        ("day", "今天"), ("weekend", "周末"), ("evening", "晚上"),
        ("trip", "旅途"), ("holiday", "假期"), ("morning", "早上"),
        ("afternoon", "下午"), ("night", "夜晚"), ("week", "一周"),
        ("vacation", "假期"),
    ],
    "help_things": [
        ("your help", "的帮忙"), ("your time", "抽时间"), ("the gift", "的礼物"),
        ("the coffee", "的咖啡"), ("the ride", "送我过来"), ("the message", "的消息"),
        ("the book", "的书"), ("the call", "的电话"), ("the invitation", "的邀请"),
        ("the card", "的卡片"),
    ],
    "sorry_reasons": [
        ("being late", "我迟到了"), ("the mistake", "我弄错了"), ("the noise", "太吵了"),
        ("the wait", "让你等了"), ("forgetting", "我忘了"), ("the trouble", "添麻烦了"),
        ("the mess", "弄得这么乱"), ("interrupting", "打断你"), ("the delay", "耽搁了"),
        ("my English", "我英语不好"),
    ],
    "places_home": [
        ("Chengdu", "成都"), ("Beijing", "北京"), ("Shanghai", "上海"),
        ("Chongqing", "重庆"), ("Yunnan", "云南"), ("Guangdong", "广东"),
        ("Sichuan", "四川"), ("the south", "南方"), ("the north", "北方"),
        ("China", "中国"),
    ],
    "life_topics": [
        ("work", "工作"), ("school", "学校"), ("family", "家人"), ("English", "英语"),
        ("weekend", "周末"), ("day", "一天"), ("trip", "旅行"),
        ("class", "课"), ("room", "房间"), ("city", "城市"),
    ],
    "likes": [
        ("coffee", "咖啡"), ("tea", "茶"), ("music", "音乐"), ("movies", "电影"),
        ("books", "书"), ("cats", "猫"), ("dogs", "狗"), ("travel", "旅行"),
        ("cooking", "做饭"), ("sports", "运动"),
    ],
    "drinks": [
        ("coffee", "咖啡"), ("tea", "茶"), ("water", "水"), ("juice", "果汁"),
        ("milk", "牛奶"), ("soda", "汽水"), ("hot water", "热水"), ("iced tea", "冰茶"),
        ("beer", "啤酒"), ("wine", "葡萄酒"),
    ],
    "drink_orders": [
        ("a cup of coffee", "一杯咖啡"), ("a cup of tea", "一杯茶"),
        ("a bottle of water", "一瓶水"), ("a glass of juice", "一杯果汁"),
        ("a glass of milk", "一杯牛奶"), ("a can of soda", "一罐汽水"),
        ("a cup of hot water", "一杯热水"), ("a glass of iced tea", "一杯冰茶"),
        ("a bottle of beer", "一瓶啤酒"), ("a glass of wine", "一杯葡萄酒"),
    ],
    "foods": [
        ("noodles", "面条"), ("rice", "米饭"), ("bread", "面包"), ("eggs", "鸡蛋"),
        ("chicken", "鸡肉"), ("beef", "牛肉"), ("fish", "鱼"), ("soup", "汤"),
        ("salad", "沙拉"), ("cake", "蛋糕"),
    ],
    "places_out": [
        ("bathroom", "洗手间"), ("station", "车站"), ("supermarket", "超市"),
        ("bank", "银行"), ("hotel", "酒店"), ("restaurant", "餐厅"),
        ("coffee shop", "咖啡店"), ("bus stop", "公交站"), ("hospital", "医院"),
        ("post office", "邮局"),
    ],
    "price_items": [
        ("ticket", "这张票"), ("room", "这个房间"), ("coffee", "这杯咖啡"), ("bag", "这个包"),
        ("book", "这本书"), ("phone", "这部手机"), ("charger", "这个充电器"),
        ("umbrella", "这把雨伞"), ("souvenir", "这个纪念品"), ("jacket", "这件夹克"),
    ],
    "request_items": [
        ("menu", "这份菜单"), ("bill", "这张账单"), ("key", "这把钥匙"),
        ("ticket", "这张票"), ("map", "这张地图"), ("receipt", "这张收据"),
        ("bag", "这个袋子"), ("pen", "这支笔"), ("phone", "这部手机"),
        ("charger", "这个充电器"),
    ],
    "pay_methods": [
        ("by card", "银行卡"), ("in cash", "现金"), ("by phone", "手机支付"),
        ("by credit card", "信用卡"), ("by mobile pay", "手机支付"),
        ("with WeChat Pay", "微信支付"), ("with Alipay", "支付宝"),
        ("by bank card", "银行卡"), ("by QR code", "二维码"), ("with Apple Pay", "苹果支付"),
    ],
    "take_methods": [
        ("cards", "银行卡"), ("cash", "现金"), ("credit cards", "信用卡"),
        ("mobile pay", "手机支付"), ("WeChat Pay", "微信支付"), ("Alipay", "支付宝"),
        ("bank cards", "银行卡"), ("Apple Pay", "苹果支付"), ("US dollars", "美元"),
        ("traveler's checks", "旅行支票"),
    ],
    "methods": [
        ("card", "银行卡"), ("cash", "现金"), ("phone", "手机"),
        ("credit card", "信用卡"), ("mobile pay", "手机支付"), ("WeChat Pay", "微信支付"),
        ("Alipay", "支付宝"), ("bank card", "银行卡"), ("QR code", "二维码"),
        ("Apple Pay", "苹果支付"),
    ],
    "events": [
        ("breakfast", "早餐"), ("lunch", "午餐"), ("dinner", "晚餐"),
        ("check-in", "入住"), ("check-out", "退房"), ("the meeting", "会议"),
        ("the train", "火车"), ("the bus", "公交"), ("the class", "课"),
        ("the movie", "电影"),
    ],
    "meet_times": [
        ("at six", "六点"), ("at seven", "七点"), ("at eight", "八点"),
        ("at nine", "九点"), ("at ten", "十点"), ("at noon", "中午"),
        ("tonight", "今晚"), ("tomorrow morning", "明天早上"),
        ("this afternoon", "今天下午"), ("next Monday", "下周一"),
    ],
    "activities": [
        ("reading", "阅读"), ("cooking", "做饭"), ("traveling", "旅行"),
        ("swimming", "游泳"), ("running", "跑步"), ("playing basketball", "打篮球"),
        ("playing golf", "打高尔夫"), ("listening to music", "听音乐"),
        ("watching movies", "看电影"), ("hiking", "徒步"),
    ],
    "verbs": [
        ("read", "阅读"), ("cook", "做饭"), ("travel", "旅行"), ("swim", "游泳"),
        ("run", "跑步"), ("play basketball", "打篮球"), ("play golf", "打高尔夫"),
        ("listen to music", "听音乐"), ("watch movies", "看电影"), ("hike", "徒步"),
    ],
    "weekend_activities": [
        ("reading books", "看书"), ("cooking meals", "做饭"), ("traveling", "旅行"),
        ("swimming", "游泳"), ("running", "跑步"), ("playing basketball", "打篮球"),
        ("playing golf", "打高尔夫"), ("listening to music", "听音乐"),
        ("watching movies", "看电影"), ("hiking", "徒步"),
    ],
    "foods_small": [
        ("hot pot", "火锅"), ("noodles", "面条"), ("sushi", "寿司"), ("pizza", "披萨"),
        ("chicken", "鸡肉"), ("beef", "牛肉"), ("fish", "鱼"), ("dumplings", "饺子"),
        ("salad", "沙拉"), ("cake", "蛋糕"),
    ],
    "music": [
        ("pop music", "流行音乐"), ("rock music", "摇滚乐"), ("classical music", "古典音乐"),
        ("jazz", "爵士乐"), ("folk music", "民谣"), ("country music", "乡村音乐"),
        ("hip-hop", "嘻哈"), ("opera", "歌剧"), ("piano music", "钢琴曲"),
        ("guitar music", "吉他曲"),
    ],
    "movies": [
        ("comedies", "喜剧"), ("action movies", "动作片"), ("love stories", "爱情片"),
        ("cartoons", "动画片"), ("horror movies", "恐怖片"), ("documentaries", "纪录片"),
        ("science fiction", "科幻片"), ("thrillers", "惊悚片"), ("old movies", "老电影"),
        ("new movies", "新电影"),
    ],
    "places_trip": [
        ("Chengdu", "成都"), ("Beijing", "北京"), ("Yunnan", "云南"),
        ("the park", "公园"), ("the beach", "海滩"), ("the mountains", "山里"),
        ("the old town", "老城"), ("the museum", "博物馆"), ("the cinema", "电影院"),
        ("the coffee shop", "咖啡店"),
    ],
    "people": [
        ("your family", "你的家人"), ("your parents", "你的父母"), ("your sister", "你的姐妹"),
        ("your brother", "你的兄弟"), ("your friend", "你的朋友"), ("your teacher", "你的老师"),
        ("your classmates", "你的同学"), ("your neighbors", "你的邻居"),
        ("your coworkers", "你的同事"), ("your best friend", "你最好的朋友"),
    ],
    "feelings": [
        ("stressed", "压力大"), ("tired", "累"), ("happy", "开心"), ("sad", "难过"),
        ("bored", "无聊"), ("busy", "忙"), ("free", "有空"), ("worried", "担心"),
        ("lonely", "孤独"), ("excited", "兴奋"),
    ],
    "hobbies": [
        ("any brothers or sisters", "有兄弟姐妹吗"), ("any pets", "养宠物吗"),
        ("any hobbies", "有什么爱好吗"), ("any plans for the weekend", "周末有什么计划吗"),
        ("any questions", "有什么问题吗"), ("any good news", "有什么好消息吗"),
        ("time", "有时间吗"), ("change", "有零钱吗"), ("a car", "有车吗"),
        ("a computer", "有电脑吗"),
    ],
    "trips": [
        ("your last trip", "上次旅行"), ("your summer holiday", "暑假"),
        ("your weekend", "周末"), ("your vacation", "假期"),
        ("your business trip", "出差"), ("your school trip", "学校旅行"),
        ("your trip to Yunnan", "云南之行"), ("your trip to Beijing", "北京之行"),
        ("your holiday", "假期"), ("your day off", "休息日"),
    ],
    "favorites": [
        {"a": "color", "az": "颜色", "b": "blue", "bz": "蓝色"},
        {"a": "season", "az": "季节", "b": "autumn", "bz": "秋天"},
        {"a": "food", "az": "食物", "b": "hot pot", "bz": "火锅"},
        {"a": "music", "az": "音乐", "b": "pop music", "bz": "流行音乐"},
        {"a": "movie", "az": "电影", "b": "comedy", "bz": "喜剧"},
        {"a": "sport", "az": "运动", "b": "basketball", "bz": "篮球"},
        {"a": "place", "az": "地方", "b": "the park", "bz": "公园"},
        {"a": "drink", "az": "饮料", "b": "tea", "bz": "茶"},
        {"a": "book", "az": "书", "b": "a travel book", "bz": "一本旅行书"},
        {"a": "animal", "az": "动物", "b": "a cat", "bz": "猫"},
    ],
    "words": [
        ("busy", "忙"), ("free", "有空"), ("tired", "累"), ("ready", "准备好"),
        ("serious", "认真"), ("sure", "确定"), ("late", "迟到"), ("okay", "可以"),
        ("different", "不同"), ("important", "重要"),
    ],
    "phrases": [
        ("that", "那个"), ("your name", "你的名字"), ("the address", "地址"),
        ("the question", "问题"), ("the last word", "最后一个词"), ("the number", "号码"),
        ("the time", "时间"), ("the price", "价格"), ("the room number", "房间号"),
        ("the way", "路线"),
    ],
    "important_topics": [
        ("the plan", "这个计划"), ("the price", "价格"), ("the time", "时间"),
        ("the place", "地点"), ("the job", "这份工作"), ("the meeting", "会议"),
        ("health", "健康"), ("family", "家人"), ("education", "教育"), ("safety", "安全"),
    ],
    "example_topics": [
        ("the word", "这个词"), ("the sentence", "这个句子"), ("the phrase", "这个短语"),
        ("the expression", "这个表达"), ("the rule", "这个规则"), ("the question", "这个问题"),
        ("the problem", "这个问题"), ("the idea", "这个想法"), ("the plan", "这个计划"),
        ("the game", "这个游戏"),
    ],
    "options": [
        ("this one", "这个"), ("that one", "那个"), ("the first one", "第一个"),
        ("the second one", "第二个"), ("the blue one", "蓝色的那个"),
        ("the red one", "红色的那个"), ("the small one", "小的那个"),
        ("the big one", "大的那个"), ("the old one", "旧的那个"),
        ("the new one", "新的那个"),
    ],
    "topics": [
        ("the plan", "这个计划"), ("the price", "价格"), ("the time", "时间"),
        ("the place", "地点"), ("the movie", "这部电影"), ("the book", "这本书"),
        ("the trip", "这次旅行"), ("the job", "这份工作"), ("the weather", "天气"),
        ("the meeting", "会议"),
    ],
    "repair_people": [
        ("your friend", "朋友"), ("your teacher", "老师"), ("your sister", "姐妹"),
        ("your brother", "兄弟"), ("your boss", "老板"), ("your family", "家人"),
        ("your classmate", "同学"), ("your neighbor", "邻居"),
        ("your coworker", "同事"), ("your partner", "搭档"),
    ],
    "repair_reasons": [
        ("being late", "我迟到了"), ("the mistake", "我弄错了"), ("the noise", "太吵了"),
        ("the wait", "让你等了"), ("forgetting", "我忘了"), ("the trouble", "添麻烦了"),
        ("the mess", "弄得这么乱"), ("interrupting", "打断你"), ("the delay", "耽搁了"),
        ("my English", "我英语不好"),
    ],
    "help_actions": [
        ("your help", "你的帮助"), ("your time", "你的时间"), ("listening", "听我说"),
        ("explaining", "解释"), ("waiting", "等我"), ("coming", "过来"),
        ("calling", "打电话"), ("understanding", "理解"), ("being so kind", "这么好"),
        ("telling me", "告诉我"),
    ],
    "repair_actions": [
        ("talk about it", "谈谈这件事"), ("think about it", "想想"), ("try again", "再试一次"),
        ("ask someone", "问问别人"), ("wait a bit", "等一下"), ("meet later", "晚点见"),
        ("start again", "重新开始"), ("take a break", "休息一下"), ("make a plan", "做个计划"),
        ("change the time", "改时间"),
    ],
    "repair_feelings": [
        ("worried", "担心"), ("excited", "兴奋"), ("unsure", "不确定"),
        ("happy", "开心"), ("sorry", "抱歉"), ("confused", "困惑"),
        ("confident", "有信心"), ("nervous", "紧张"), ("okay", "还好"),
        ("curious", "好奇"),
    ],
    "qualities": [
        ("kind", "好"), ("patient", "有耐心"), ("honest", "诚实"), ("helpful", "热心"),
        ("friendly", "友好"), ("understanding", "理解"), ("clear", "清楚"),
        ("calm", "冷静"), ("open", "坦诚"), ("fair", "公平"),
    ],
    "call_services": [
        ("call a taxi", "叫出租车"), ("call a doctor", "叫医生"), ("call the police", "叫警察"),
        ("call a repair person", "叫维修师傅"), ("call room service", "叫客房服务"),
        ("call the front desk", "打给前台"), ("call an ambulance", "叫救护车"),
        ("call a tow truck", "叫拖车"), ("call the hotel", "给酒店打电话"),
        ("call my friend", "给我朋友打电话"),
    ],
    "services": [
        ("a taxi", "叫一辆出租车"), ("a doctor's appointment", "预约医生"),
        ("room service", "叫客房服务"), ("a wake-up call", "预订叫醒服务"),
        ("a repair person", "找维修师傅"), ("a table for two", "订两人桌"),
        ("a ticket", "买一张票"), ("a receipt", "拿一张收据"),
        ("a bag", "拿一个袋子"), ("a room", "订一个房间"),
    ],
    "need_items": [
        ("a pen", "一支笔"), ("a phone", "一部手机"), ("a charger", "一个充电器"),
        ("an umbrella", "一把雨伞"), ("a bag", "一个袋子"), ("a ticket", "一张票"),
        ("a map", "一张地图"), ("a key", "一把钥匙"), ("a room", "一个房间"),
        ("a receipt", "一张收据"),
    ],
    "smaller_items": [
        ("a smaller room", "更小的房间"), ("a smaller bag", "更小的包"),
        ("a smaller jacket", "更小的夹克"), ("a smaller shirt", "更小的衬衫"),
        ("smaller shoes", "更小的鞋"), ("a smaller table", "更小的桌子"),
        ("a smaller cup", "更小的杯子"), ("a smaller plate", "更小的盘子"),
        ("a smaller box", "更小的盒子"), ("a smaller size", "更小的尺码"),
    ],
    "take_items": [
        ("ticket", "这张票"), ("bag", "这个包"), ("book", "这本书"), ("phone", "这部手机"),
        ("umbrella", "这把雨伞"), ("jacket", "这件夹克"), ("souvenir", "这个纪念品"),
        ("map", "这张地图"), ("room", "这个房间"), ("charger", "这个充电器"),
    ],
    "speech": [
        ("slowly", "慢"), ("clearly", "清楚"), ("loudly", "大声"),
        ("simply", "简单"), ("quietly", "小声"), ("politely", "礼貌"),
        ("naturally", "自然"), ("specifically", "具体"), ("in detail", "详细"),
        ("directly", "直接"),
    ],
    "problem_items": [
        ("room", "房间"), ("bill", "账单"), ("key", "钥匙"), ("phone", "手机"),
        ("shower", "淋浴"), ("air conditioner", "空调"), ("Wi-Fi", "无线网"),
        ("TV", "电视"), ("door", "门"), ("water", "水"),
    ],
    "paid_tasks": [
        ("buy a ticket", "买票"), ("send a package", "寄包裹"), ("see a doctor", "看医生"),
        ("call a taxi", "叫出租车"), ("change money", "换钱"), ("order food", "点餐"),
        ("stay one night", "住一晚"), ("park here", "在这里停车"),
        ("wash clothes", "洗衣服"), ("print a page", "打印一页"),
    ],
    "included": [
        ("breakfast", "早餐"), ("Wi-Fi", "无线网"), ("parking", "停车"),
        ("service", "服务费"), ("tax", "税"), ("delivery", "配送"),
        ("insurance", "保险"), ("dinner", "晚餐"), ("water", "水"),
        ("coffee", "咖啡"),
    ],
    "help_needs": [
        ("my bags", "拿行李"), ("my room", "处理房间"), ("the bill", "看账单"),
        ("the form", "填表"), ("the door", "开门"), ("the phone", "修手机"),
        ("the ticket", "改票"), ("the key", "开锁"), ("the Wi-Fi", "连无线网"),
        ("the shower", "修淋浴"),
    ],
    "extras": [
        ("extra towels", "多余的毛巾"), ("extra blankets", "多余的毯子"),
        ("extra pillows", "多余的枕头"), ("hangers", "衣架"), ("slippers", "拖鞋"),
        ("toothbrushes", "牙刷"), ("shampoo", "洗发水"), ("soap", "肥皂"),
        ("toilet paper", "卫生纸"), ("bottled water", "瓶装水"),
    ],
    "recommend": [
        ("restaurant", "餐厅"), ("coffee shop", "咖啡店"), ("hotel", "酒店"),
        ("taxi company", "出租车公司"), ("doctor", "医生"), ("dentist", "牙医"),
        ("pharmacy", "药店"), ("museum", "博物馆"), ("park", "公园"),
        ("tour", "旅行团"),
    ],
    "places_service": [
        ("bathroom", "洗手间"), ("station", "车站"), ("bank", "银行"),
        ("hospital", "医院"), ("pharmacy", "药店"), ("hotel", "酒店"),
        ("ticket office", "售票处"), ("bus stop", "公交站"), ("supermarket", "超市"),
        ("post office", "邮局"),
    ],
    "have_items": [
        ("a menu", "菜单"), ("a map", "地图"), ("a room", "房间"), ("a ticket", "票"),
        ("a charger", "充电器"), ("an umbrella", "雨伞"), ("a bag", "袋子"),
        ("a pen", "笔"), ("a phone", "手机"), ("a key", "钥匙"),
    ],
    "service_tasks": [
        ("check in", "办理入住"), ("check out", "退房"), ("order food", "点餐"),
        ("pay the bill", "买单"), ("buy a ticket", "买票"), ("send a package", "寄包裹"),
        ("open an account", "开户"), ("see a doctor", "看医生"), ("call a taxi", "叫出租车"),
        ("change money", "换钱"),
    ],
    "open_places": [
        ("bank", "银行"), ("pharmacy", "药店"), ("hotel", "酒店"),
        ("ticket office", "售票处"), ("supermarket", "超市"), ("post office", "邮局"),
        ("restaurant", "餐厅"), ("museum", "博物馆"), ("cinema", "电影院"),
        ("coffee shop", "咖啡店"),
    ],
    "free_items": [
        ("breakfast", "早餐"), ("Wi-Fi", "无线网"), ("parking", "停车"),
        ("coffee", "咖啡"), ("water", "水"), ("the newspaper", "报纸"),
        ("the shuttle", "接驳车"), ("the gym", "健身房"), ("the pool", "泳池"),
        ("the airport pick-up", "机场接送"),
    ],
    "service_methods": [
        ("card", "银行卡"), ("cash", "现金"), ("phone", "手机"),
        ("credit card", "信用卡"), ("mobile pay", "手机支付"), ("WeChat Pay", "微信支付"),
        ("Alipay", "支付宝"), ("bank card", "银行卡"), ("QR code", "二维码"),
        ("Apple Pay", "苹果支付"),
    ],
}

PATTERNS = {
    "chat-01-hello": [
        ("Nice to meet you, {x}.", "很高兴认识你，{z}。", "names", "句型：Nice to meet you + 人名。"),
        ("Good morning, {x}.", "早上好，{z}。", "names", "上午见面时，在问候后加名字更自然。"),
        ("How are you, {x}?", "{z}，你好吗？", "names", "问候近况；回答可以说 I'm fine, thanks."),
        ("Thank you for {x}.", "谢谢你{z}。", "help_things", "句型：Thank you for + 名词/动名词。"),
        ("Sorry for {x}.", "对不起，{z}。", "sorry_reasons", "道歉时先说 Sorry for，再说原因。"),
        ("Have a nice {x}.", "祝你{z}愉快。", "nice_times", "分别时的祝福：Have a nice + 时间/活动。"),
        ("See you {x}.", "{z}见。", "times", "道别：See you + 时间。"),
        ("How is your {x}?", "你的{z}怎么样？", "life_topics", "问近况：How is your + 名词？"),
        ("I'm from {x}.", "我来自{z}。", "places_home", "介绍来处：I'm from + 地点。"),
        ("I live in {x}.", "我住在{z}。", "places_home", "说自己住在哪里：I live in + 地点。"),
        ("I like {x}.", "我喜欢{z}。", "likes", "表达喜好：I like + 名词/动名词。"),
        ("Do you like {x}?", "你喜欢{z}吗？", "likes", "问喜好：Do you like + 名词？"),
        ("This is my friend, {x}.", "这是我的朋友，{z}。", "names", "介绍朋友：This is my friend + 名字。"),
        ("Welcome to {x}.", "欢迎来到{z}。", "places_home", "欢迎别人：Welcome to + 地点。"),
        ("Thanks for coming, {x}.", "谢谢你过来，{z}。", "names", "活动结束时，点名道谢更亲切。"),
        ("Good night, {x}.", "晚安，{z}。", "names", "睡前道别，加名字更自然。"),
        ("I'm happy to see you, {x}.", "很高兴见到你，{z}。", "names", "见面时表达高兴：I'm happy to see you。"),
        ("Please say hello to {x}.", "请替我向{z}问好。", "names", "托人问候：say hello to + 人。"),
        ("How old are you, {x}?", "{z}，你多大了？", "names", "问年龄：How old are you？"),
        ("I'm glad you came, {x}.", "我很高兴你来了，{z}。", "names", "欢迎对方到来：I'm glad you came。"),
    ],
    "chat-02-needs": [
        ("I'd like {x}, please.", "我想要{z}，谢谢。", "drink_orders", "礼貌点单：I'd like + 数量 + 饮料 + please。"),
        ("Can I have {x}?", "可以给我{z}吗？", "drink_orders", "请求：Can I have + 数量 + 饮料？"),
        ("Do you have {x}?", "你们有{z}吗？", "foods", "问有没有：Do you have + 名词？"),
        ("I'd like some {x}, please.", "我想要一些{z}，谢谢。", "foods", "点餐：I'd like some + 食物。"),
        ("Where is the {x}?", "{z}在哪里？", "places_out", "问地点：Where is the + 地点？"),
        ("How much is the {x}?", "{z}多少钱？", "price_items", "问价格：How much is the + 名词？"),
        ("Can I pay {x}?", "可以用{z}吗？", "pay_methods", "问支付方式：pay + 方式。"),
        ("I need {x}.", "我需要{z}。", "need_items", "表达需要：I need + 名词。"),
        ("Is there a {x} near here?", "附近有{z}吗？", "places_out", "问附近有没有：Is there a + 地点 + near here？"),
        ("What time is {x}?", "{z}是几点？", "events", "问时间：What time is + 活动？"),
        ("Can I have the {x}, please?", "请给我{z}。", "request_items", "要东西：Can I have the + 名词 + please？"),
        ("I'll take the {x}.", "我要{z}。", "take_items", "决定购买：I'll take the + 名词。"),
        ("Do you have {x}?", "有{z}吗？", "smaller_items", "问尺码/大小：Do you have + 比较级 + 名词？"),
        ("Where can I buy {x}?", "我在哪里能买到{z}？", "foods", "问购买地点：Where can I buy + 名词？"),
        ("I'm looking for the {x}.", "我在找{z}。", "places_out", "找地方：I'm looking for the + 地点。"),
        ("Can you {x} for me?", "你能帮我{z}吗？", "call_services", "请人帮忙：Can you + 动作 + for me？"),
        ("I'd like to {x}.", "我想{z}。", "service_tasks", "表达意愿：I'd like to + 动词原形。"),
        ("Can we meet {x}?", "我们{z}见可以吗？", "meet_times", "约时间：Can we meet + 时间？"),
        ("Could you give me the {x}, please?", "能给我{z}吗？", "request_items", "礼貌请求：Could you give me the + 名词？"),
        ("I'm here to {x}.", "我来{z}。", "service_tasks", "说明来意：I'm here to + 动词原形。"),
    ],
    "chat-03-smalltalk": [
        ("Do you like {x}?", "你喜欢{z}吗？", "activities", "问爱好：Do you like + 动名词。"),
        ("I like {x}.", "我喜欢{z}。", "activities", "表达爱好：I like + 动名词。"),
        ("I don't like {x}.", "我不喜欢{z}。", "activities", "表达不喜欢：I don't like + 动名词。"),
        ("How often do you {x}?", "你多久{z}一次？", "verbs", "问频率：How often do you + 动词原形？"),
        ("I usually {x} on weekends.", "我周末通常{z}。", "verbs", "说习惯：I usually + 动词 + on weekends。"),
        ("Have you tried {x}?", "你吃过{z}吗？", "foods_small", "问经历：Have you tried + 食物？"),
        ("I love {x}.", "我爱{z}。", "music", "表达喜欢：I love + 名词。"),
        ("Do you like {x}?", "你喜欢{z}吗？", "movies", "问电影偏好：Do you like + 电影类型？"),
        ("I'm good at {x}.", "我擅长{z}。", "activities", "说自己擅长：be good at + 动名词。"),
        ("Are you good at {x}?", "你擅长{z}吗？", "activities", "问对方擅长什么：Are you good at + 动名词？"),
        ("I'm interested in {x}.", "我对{z}感兴趣。", "activities", "表达兴趣：be interested in + 动名词。"),
        ("Where did you go on {x}?", "你{z}去哪儿了？", "trips", "问旅行：Where did you go on + 假期/旅行？"),
        ("How was {x}?", "{z}怎么样？", "trips", "问过去经历：How was + 旅行/假期？"),
        ("Do you have {x}?", "你{z}？", "hobbies", "问拥有/爱好：Do you have + 名词？"),
        ("I spend my weekend {x}.", "我周末花时间{z}。", "weekend_activities", "说周末安排：spend + 时间 + 动名词。"),
        ("What do you do when you're {x}?", "你{z}时做什么？", "feelings", "问应对方式：when you're + 形容词。"),
        ("What's your favorite {a}?", "你最喜欢什么{az}？", "favorites", "问最喜欢的事物：What's your favorite + 类别？"),
        ("My favorite {a} is {b}.", "我最喜欢的{az}是{bz}。", "favorites", "回答喜好：My favorite + 类别 + is + 事物。"),
        ("I often {x} after work.", "我下班后常{z}。", "verbs", "说习惯：often + 动词 + after work。"),
        ("What do you like about {x}?", "你喜欢{z}的什么？", "places_trip", "问喜欢的原因：What do you like about + 名词？"),
    ],
    "chat-04-repair": [
        ("Could you say {x} again?", "你能再说一遍{z}吗？", "phrases", "请对方重复：Could you say + 内容 + again？"),
        ("What does {x} mean?", "{z}是什么意思？", "words", "问词义：What does + 词 + mean？"),
        ("Do you mean {x}?", "你是指{z}吗？", "options", "确认理解：Do you mean + 选项？"),
        ("I think {x} is important.", "我觉得{z}很重要。", "important_topics", "表达观点：I think + 主语 + is important。"),
        ("I'm not sure about {x}.", "我对{z}不太确定。", "topics", "表达不确定：be not sure about + 名词。"),
        ("I agree with {x}.", "我同意{z}的看法。", "repair_people", "表示同意：agree with + 人。"),
        ("I'm sorry for {x}.", "对不起，{z}。", "repair_reasons", "道歉：Sorry for + 原因。"),
        ("Thanks for {x}.", "谢谢你{z}。", "help_actions", "道谢：Thanks for + 名词/动名词。"),
        ("Can you explain {x}?", "你能解释一下{z}吗？", "example_topics", "请求解释：Can you explain + 名词？"),
        ("Let's talk about {x}.", "我们谈谈{z}吧。", "topics", "提出话题：Let's talk about + 名词。"),
        ("That's not what I meant about {x}.", "关于{z}，我不是那个意思。", "topics", "澄清误会：That's not what I meant about + 名词。"),
        ("I don't quite understand {x}.", "我不太理解{z}。", "topics", "表达没听懂：don't quite understand + 名词。"),
        ("Could you give me an example of {x}?", "你能给我举一个{z}的例子吗？", "example_topics", "请求举例：an example of + 名词。"),
        ("I see your point about {x}.", "我明白你对{z}的看法。", "topics", "表示理解：I see your point about + 名词。"),
        ("Maybe we should {x}.", "也许我们应该{z}。", "repair_actions", "提建议：Maybe we should + 动词原形。"),
        ("I feel {x} about it.", "我对此感觉{z}。", "repair_feelings", "表达感受：I feel + 形容词 + about it。"),
        ("Are you sure about {x}?", "你确定{z}吗？", "topics", "确认对方：Are you sure about + 名词？"),
        ("Thanks for being {x}.", "谢谢你这么{z}。", "qualities", "感谢对方的态度：Thanks for being + 形容词。"),
        ("I didn't catch {x}.", "我没听清{z}。", "phrases", "没听清：I didn't catch + 内容。"),
        ("Could you speak more {x}?", "你能说得更{z}吗？", "speech", "请求调整语速/方式：speak more + 副词。"),
    ],
    "chat-05-life": [
        ("I'd like {x}, please.", "我想{z}，谢谢。", "services", "礼貌请求服务：I'd like + 服务 + please。"),
        ("Where is the {x}?", "{z}在哪里？", "places_service", "问服务地点：Where is the + 地点？"),
        ("How much is the {x}?", "{z}多少钱？", "price_items", "问价格：How much is the + 名词？"),
        ("Can I have the {x}, please?", "请给我{z}。", "request_items", "要东西：Can I have the + 名词？"),
        ("I need to {x}.", "我需要{z}。", "service_tasks", "表达需要：I need to + 动词原形。"),
        ("Can I pay {x}?", "可以用{z}吗？", "pay_methods", "问支付方式：pay + 方式。"),
        ("Is there a {x} near here?", "附近有{z}吗？", "places_service", "问附近设施：Is there a + 地点？"),
        ("What time is {x}?", "{z}是几点？", "events", "问时间：What time is + 活动？"),
        ("Do you have {x}?", "你们有{z}吗？", "have_items", "问有没有：Do you have + 名词？"),
        ("I'm looking for the {x}.", "我在找{z}。", "places_service", "找地方：I'm looking for the + 地点。"),
        ("Could I have {x}, please?", "我可以{z}吗？", "services", "更礼貌的请求：Could I have + 服务？"),
        ("Is {x} free?", "{z}免费吗？", "free_items", "问是否免费：Is + 名词 + free？"),
        ("Where can I {x}?", "我在哪里可以{z}？", "service_tasks", "问办理地点：Where can I + 动词原形？"),
        ("Can you {x} for me?", "你能帮我{z}吗？", "call_services", "请人帮忙：Can you + 动作 + for me？"),
        ("I'd like to {x}.", "我想{z}。", "service_tasks", "表达意愿：I'd like to + 动词原形。"),
        ("Is the {x} open now?", "{z}现在开门吗？", "open_places", "问营业：Is the + 地点 + open now？"),
        ("Do you take {x}?", "你们收{z}吗？", "take_methods", "问支付：Do you take + 支付方式？"),
        ("I'm having a problem with the {x}.", "我的{z}有问题。", "problem_items", "说明问题：have a problem with the + 名词。"),
        ("Could you tell me where the {x} is?", "你能告诉我{z}在哪里吗？", "places_service", "礼貌问路：tell me where the + 地点 + is。"),
        ("Can I get {x}, please?", "我可以{z}吗？", "services", "请求服务：Can I get + 服务 + please？"),
        ("How much does it cost to {x}?", "{z}要多少钱？", "paid_tasks", "问费用：How much does it cost to + 动词原形？"),
        ("Is {x} included?", "{z}包含在内吗？", "included", "问包含项：Is + 名词 + included？"),
        ("Can you help me find the {x}?", "你能帮我找{z}吗？", "places_service", "请求找地点：help me find the + 地点。"),
        ("Could you help me {x}?", "你能帮我{z}吗？", "service_tasks", "请求帮忙：help me + 动词原形。"),
        ("Where is the nearest {x}?", "最近的{z}在哪里？", "places_service", "问最近的地点：the nearest + 地点。"),
        ("Do you have any {x}?", "你们有{z}吗？", "extras", "问有没有：Do you have any + 名词？"),
        ("Could you recommend a good {x}?", "你能推荐一个不错的{z}吗？", "recommend", "请推荐：recommend a good + 名词。"),
    ],
}


def build_lines(deck_id: str, exclude=None):
    """Return 180 unique (english, chinese, hint) lines for one chat deck.

    ``exclude`` is a set of normalised English keys that are already used by
    curated pairs or older courses.  Each deck defines 200 candidates so that
    a few pattern lines colliding with existing material can be skipped.
    """
    if deck_id not in PATTERNS:
        raise KeyError(deck_id)
    exclude = exclude or set()
    candidates = []
    for en, zh, bank_name, hint in PATTERNS[deck_id]:
        bank = BANKS[bank_name]
        for item in bank:
            values = item if isinstance(item, dict) else {"x": item[0], "z": item[1]}
            candidates.append((en.format(**values), zh.format(**values), hint))
    keys = [_norm(line[0]) for line in candidates]
    if len(set(keys)) != len(keys):
        raise RuntimeError(f"{deck_id}: duplicate generated line")
    selected = [line for line in candidates if _norm(line[0]) not in exclude]
    if len(selected) < 180:
        raise RuntimeError(f"{deck_id}: only {len(selected)} unique lines after exclusion")
    return selected[:180]


if __name__ == "__main__":
    for deck_id in PATTERNS:
        print(deck_id, len(build_lines(deck_id)))
