#!/usr/bin/env python3
"""追加「聊天阶梯」课程包。

设计目标：不追求长句，而是把真实聊天拆成可复用的问答对。
每课 60 对 = 120 句；按每天 8 句学习，正好 15 天。
五门课共 600 句，约 75 天，足够从打招呼走到能把天聊下去。
"""
import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).parent
sys.path.insert(0, str(ROOT))
import add_extra_sentences as A  # noqa: E402
import chat_patterns  # noqa: E402

SOURCE = ROOT / "data" / "decks_source.json"


DECKS = [
    {
        "id": "chat-01-hello",
        "title": "聊天 01 · 先开口",
        "subtitle": "问候、名字、感谢、道歉：每次只多一句",
        "level": "A0",
        "accent": "lime",
        "pairs": [
            ("Hi!", "嗨！", "Hey!", "嘿！"),
            ("Good morning.", "早上好。", "Morning!", "早上好！"),
            ("How are you?", "你好吗？", "I'm fine, thanks.", "我很好，谢谢。"),
            ("What's your name?", "你叫什么名字？", "My name is Lily.", "我叫莉莉。"),
            ("I'm Tom.", "我是汤姆。", "Nice to meet you.", "很高兴认识你。"),
            ("Nice to meet you too.", "我也很高兴认识你。", "See you later.", "回头见。"),
            ("Thank you.", "谢谢你。", "You're welcome.", "不客气。"),
            ("Sorry.", "对不起。", "That's okay.", "没关系。"),
            ("Excuse me.", "打扰一下。", "Yes?", "怎么了？"),
            ("Are you ready?", "你准备好了吗？", "I'm ready.", "我准备好了。"),
            ("Do you speak English?", "你说英语吗？", "A little.", "会说一点。"),
            ("Can you help me?", "你能帮我吗？", "Of course.", "当然可以。"),
            ("Is this your bag?", "这是你的包吗？", "Yes, it is.", "是的。"),
            ("Is that your car?", "那是你的车吗？", "No, it isn't.", "不是。"),
            ("Are you from China?", "你来自中国吗？", "Yes, I am.", "是的。"),
            ("Where are you from?", "你来自哪里？", "I'm from Chengdu.", "我来自成都。"),
            ("Do you live here?", "你住在这里吗？", "Yes, I do.", "是的。"),
            ("Do you like it here?", "你喜欢这里吗？", "I like it very much.", "我很喜欢。"),
            ("How's the weather?", "天气怎么样？", "It's nice today.", "今天天气很好。"),
            ("Is it cold?", "冷吗？", "Just a little.", "有一点。"),
            ("I'm hungry.", "我饿了。", "Me too.", "我也是。"),
            ("I'm tired.", "我累了。", "Take a rest.", "休息一下。"),
            ("I'm happy.", "我很开心。", "That's great.", "太好了。"),
            ("I'm busy.", "我很忙。", "No problem.", "没问题。"),
            ("See you tomorrow.", "明天见。", "See you.", "再见。"),
            ("Have a nice day.", "祝你今天愉快。", "You too.", "你也是。"),
            ("Good night.", "晚安。", "Sleep well.", "睡个好觉。"),
            ("How do you say this?", "这个怎么说？", "I don't know.", "我不知道。"),
            ("Can you say it again?", "你能再说一遍吗？", "Sure.", "可以。"),
            ("Do you understand?", "你明白吗？", "I understand.", "我明白。"),
            ("I don't understand.", "我不明白。", "Let me help.", "我来帮你。"),
            ("What does this mean?", "这是什么意思？", "It means \"hello\".", "它的意思是“你好”。"),
            ("Is it correct?", "对吗？", "Yes, very good.", "对，很好。"),
            ("I'm learning English.", "我在学英语。", "Good for you.", "真棒。"),
            ("Do you have a minute?", "你有空吗？", "Yes, go ahead.", "有，你说。"),
            ("May I ask a question?", "我可以问个问题吗？", "Sure, ask away.", "当然，问吧。"),
            ("What time is it?", "几点了？", "It's three o'clock.", "三点了。"),
            ("Where is the station?", "车站在哪里？", "It's near here.", "就在附近。"),
            ("How much is this?", "这个多少钱？", "Ten yuan.", "十块钱。"),
            ("Can I try it?", "我可以试试吗？", "Go ahead.", "试吧。"),
            ("I'd like a coffee.", "我想要一杯咖啡。", "Here you are.", "给你。"),
            ("Do you want water?", "你要喝水吗？", "Yes, please.", "要，谢谢。"),
            ("Do you need help?", "你需要帮助吗？", "No, thanks.", "不用，谢谢。"),
            ("Are you OK?", "你还好吧？", "I'm fine.", "我没事。"),
            ("That's a good idea.", "好主意。", "I think so.", "我也觉得。"),
            ("Let's go.", "走吧。", "Okay.", "好。"),
            ("Let's try again.", "再试一次吧。", "All right.", "行。"),
            ("Wait a moment.", "等一下。", "Take your time.", "慢慢来。"),
            ("Come with me.", "跟我来。", "I'm coming.", "我来了。"),
            ("This way, please.", "这边请。", "Thanks for showing me.", "谢谢你带路。"),
            ("It's very nice.", "这个很好。", "I like it too.", "我也喜欢。"),
            ("It's too expensive.", "太贵了。", "I agree.", "我同意。"),
            ("I'm sorry to hear that.", "听到这个我很难过。", "That's kind of you.", "你真好。"),
            ("Congratulations!", "恭喜！", "I'm so happy.", "我太开心了。"),
            ("Happy birthday!", "生日快乐！", "Thanks for remembering.", "谢谢你还记得。"),
            ("Good luck!", "祝你好运！", "Thanks.", "谢谢。"),
            ("Long time no see.", "好久不见。", "Good to see you.", "见到你真好。"),
            ("How's it going?", "最近怎么样？", "Pretty good.", "挺好的。"),
            ("What's new?", "有什么新鲜事吗？", "Nothing much.", "没什么特别的。"),
            ("Have a good weekend.", "周末愉快。", "Thanks, same to you.", "谢谢，你也是。"),
        ],
    },
    {
        "id": "chat-02-needs",
        "title": "聊天 02 · 日常需求",
        "subtitle": "吃饭、买东西、问路、约时间：把需要说清楚",
        "level": "A1",
        "accent": "sky",
        "pairs": [
            ("What time do you get up?", "你几点起床？", "I get up at seven.", "我七点起床。"),
            ("What do you eat for breakfast?", "你早饭吃什么？", "I eat eggs and bread.", "我吃鸡蛋和面包。"),
            ("Do you drink coffee?", "你喝咖啡吗？", "Yes, every morning.", "喝，每天早上都喝。"),
            ("How much coffee do you drink?", "你喝多少咖啡？", "Just one cup.", "就一杯。"),
            ("I'm really hungry.", "我真的饿了。", "Let's have lunch.", "我们去吃午饭吧。"),
            ("What would you like to eat?", "你想吃什么？", "I'd like some noodles.", "我想吃面条。"),
            ("Do you like spicy food?", "你喜欢吃辣吗？", "Yes, I love it.", "喜欢，我很爱。"),
            ("Can I have the menu?", "可以给我菜单吗？", "Of course, here it is.", "当然，给你。"),
            ("What do you recommend?", "你推荐什么？", "The beef noodles are good.", "牛肉面不错。"),
            ("I'd like this one.", "我要这个。", "Sure, one moment.", "好，稍等。"),
            ("Is this seat free?", "这个座位空着吗？", "Yes, please sit down.", "是，请坐。"),
            ("Can I sit here?", "我可以坐这里吗？", "Sure, go ahead.", "可以，坐吧。"),
            ("Where is the bathroom?", "洗手间在哪里？", "It's over there.", "在那边。"),
            ("How much is it?", "这个多少钱？", "It's twenty yuan.", "二十块。"),
            ("Can I pay by card?", "可以刷卡吗？", "Yes, you can.", "可以。"),
            ("Do you have a smaller size?", "有更小一码的吗？", "Yes, here you are.", "有，给你。"),
            ("Does this come in blue?", "这个有蓝色的吗？", "Yes, it does.", "有。"),
            ("Can I try this on?", "我可以试穿吗？", "Yes, the fitting room is there.", "可以，试衣间在那边。"),
            ("It fits well.", "很合身。", "It looks good on you.", "你穿很好看。"),
            ("I'll take it.", "我买了。", "Great.", "好的。"),
            ("Where is the supermarket?", "超市在哪里？", "It's next to the bank.", "在银行旁边。"),
            ("How do I get there?", "怎么去那里？", "Go straight and turn left.", "直走，然后左转。"),
            ("Is it far?", "远吗？", "Not very far.", "不太远。"),
            ("Can I walk there?", "我可以走过去吗？", "Yes, about ten minutes.", "可以，大约十分钟。"),
            ("Which bus goes there?", "哪路公交车到那里？", "The number ten bus.", "十路公交。"),
            ("When does the next bus come?", "下一班公交什么时候来？", "In five minutes.", "五分钟后。"),
            ("Is this the right bus?", "这趟车对吗？", "Yes, you're on the right bus.", "对，你上对车了。"),
            ("Where should I get off?", "我应该在哪站下？", "At the next stop.", "下一站。"),
            ("Do you have a map?", "你有地图吗？", "Yes, here is one.", "有，这里有一张。"),
            ("I'm lost.", "我迷路了。", "Can I help you?", "需要我帮忙吗？"),
            ("What's the name of the street?", "这条街叫什么？", "It's Green Street.", "叫绿街。"),
            ("Is there a hotel near here?", "附近有酒店吗？", "Yes, around the corner.", "有，就在拐角。"),
            ("I have a reservation.", "我有预订。", "May I have your name?", "请问你叫什么名字？"),
            ("I'd like to check in.", "我想办理入住。", "Here is your key.", "这是你的钥匙。"),
            ("What time is breakfast?", "早饭几点？", "From seven to ten.", "七点到十点。"),
            ("Is there Wi-Fi?", "有无线网吗？", "Yes, the password is on the card.", "有，密码在卡上。"),
            ("Could I have more water?", "可以再给我点水吗？", "Certainly, right away.", "当然，马上来。"),
            ("The room is too hot.", "房间太热了。", "I'll check it.", "我检查一下。"),
            ("Can I have a wake-up call?", "可以给我个叫醒服务吗？", "Sure, what time?", "可以，几点？"),
            ("I'd like to check out.", "我想退房。", "One moment, please.", "请稍等。"),
            ("Do you have time tomorrow?", "你明天有空吗？", "Yes, in the afternoon.", "有，下午有空。"),
            ("Are you free tonight?", "你今晚有空吗？", "I'm sorry, I'm busy.", "抱歉，我很忙。"),
            ("Let's meet at six.", "我们六点见吧。", "That works for me.", "我可以。"),
            ("Where shall we meet?", "我们在哪儿见？", "At the coffee shop.", "在咖啡店。"),
            ("Can we meet later?", "我们可以晚点见吗？", "Sure, no problem.", "可以，没问题。"),
            ("I'll call you.", "我给你打电话。", "Sounds good.", "好的。"),
            ("Can I have your number?", "可以给我你的号码吗？", "Sure, let me write it down.", "可以，我写下来。"),
            ("My phone is out of power.", "我手机没电了。", "You can use my charger.", "你可以用我的充电器。"),
            ("I'll be there in ten minutes.", "我十分钟后到。", "No rush.", "不着急。"),
            ("I'm on my way.", "我在路上了。", "See you soon.", "一会儿见。"),
            ("Sorry, I'm late.", "抱歉，我迟到了。", "That's all right.", "没关系。"),
            ("The traffic was bad.", "路上堵车了。", "I see.", "我明白。"),
            ("Do you need a ride?", "你要搭车吗？", "Yes, thanks.", "要，谢谢。"),
            ("Can you pick me up?", "你能来接我吗？", "Sure, where are you?", "可以，你在哪儿？"),
            ("What's your address?", "你的地址是什么？", "It's on the card.", "在卡上。"),
            ("I'll send you the location.", "我把位置发给你。", "Great, thanks.", "好，谢谢。"),
            ("Are we still on for today?", "我们今天还约吗？", "Yes, of course.", "当然。"),
            ("Can we change the time?", "我们可以改时间吗？", "What time works for you?", "你什么时间方便？"),
            ("Something came up.", "临时有事。", "No problem, let's reschedule.", "没问题，我们改约。"),
            ("Thanks for your time.", "谢谢你抽时间。", "My pleasure.", "我的荣幸。"),
        ],
    },
    {
        "id": "chat-03-smalltalk",
        "title": "聊天 03 · 闲聊延续",
        "subtitle": "周末、爱好、工作、家人：让话题接得下去",
        "level": "A1",
        "accent": "coral",
        "pairs": [
            ("How was your weekend?", "你周末过得怎么样？", "It was great.", "很棒。"),
            ("What did you do?", "你做了什么？", "I went shopping.", "我去逛街了。"),
            ("Did you go anywhere?", "你去哪儿玩了吗？", "I went to the park.", "我去了公园。"),
            ("The weather was nice.", "天气很好。", "Yes, it was lovely.", "是，很舒服。"),
            ("What do you do on weekends?", "你周末一般做什么？", "I usually relax at home.", "我通常在家休息。"),
            ("Do you like movies?", "你喜欢看电影吗？", "Yes, I love movies.", "喜欢，我很爱看电影。"),
            ("What kind of movies do you like?", "你喜欢哪种电影？", "I like comedies.", "我喜欢喜剧。"),
            ("Have you seen this movie?", "你看过这部电影吗？", "No, not yet.", "还没看过。"),
            ("What did you think of it?", "你觉得怎么样？", "I thought it was good.", "我觉得不错。"),
            ("Who was in it?", "里面有谁？", "I don't remember the name.", "我不记得名字了。"),
            ("Do you like music?", "你喜欢音乐吗？", "Yes, very much.", "喜欢，很喜欢。"),
            ("What kind of music do you listen to?", "你听什么音乐？", "I like pop music.", "我喜欢流行乐。"),
            ("Can you play the guitar?", "你会弹吉他吗？", "Only a little.", "只会一点。"),
            ("Do you play any sports?", "你做什么运动吗？", "I play basketball.", "我打篮球。"),
            ("How often do you play?", "你多久打一次？", "Twice a week.", "一周两次。"),
            ("Are you good at it?", "你打得好吗？", "Not really, but I enjoy it.", "不算好，但我喜欢。"),
            ("Do you like to travel?", "你喜欢旅行吗？", "Yes, I really do.", "喜欢，真的很喜欢。"),
            ("Where did you go last year?", "你去年去哪儿了？", "I went to Yunnan.", "我去了云南。"),
            ("How was the trip?", "旅行怎么样？", "It was wonderful.", "非常棒。"),
            ("What did you like most?", "你最喜欢什么？", "The food and the weather.", "食物和天气。"),
            ("What do you do for work?", "你做什么工作？", "I'm a teacher.", "我是老师。"),
            ("Do you like your job?", "你喜欢你的工作吗？", "Yes, I enjoy it.", "喜欢。"),
            ("Is it hard?", "难吗？", "Sometimes, but interesting.", "有时难，但很有意思。"),
            ("How long have you worked there?", "你在那儿工作多久了？", "For three years.", "三年了。"),
            ("What are you studying?", "你在学什么？", "I'm studying English.", "我在学英语。"),
            ("Is it difficult?", "难吗？", "A little, but I'm learning.", "有一点，但我在学。"),
            ("How do you study?", "你怎么学？", "I practice every day.", "我每天练习。"),
            ("Do you have any hobbies?", "你有什么爱好？", "I like reading and cooking.", "我喜欢看书和做饭。"),
            ("What are you reading now?", "你现在看什么书？", "A book about travel.", "一本关于旅行的书。"),
            ("Is it good?", "好看吗？", "Yes, I really like it.", "好看，我很喜欢。"),
            ("Do you have any pets?", "你养宠物吗？", "Yes, I have a cat.", "养，我有一只猫。"),
            ("What's its name?", "它叫什么？", "Its name is Mimi.", "它叫咪咪。"),
            ("It's very cute.", "它很可爱。", "Thanks, she's very friendly.", "谢谢，她很亲人。"),
            ("Do you have brothers or sisters?", "你有兄弟姐妹吗？", "I have one sister.", "我有一个妹妹。"),
            ("Is she older or younger?", "她比你大还是小？", "She's younger.", "她比我小。"),
            ("Do you get along?", "你们相处得好吗？", "Yes, we do.", "好。"),
            ("What's your family like?", "你家人怎么样？", "We're very close.", "我们很亲。"),
            ("Where do your parents live?", "你父母住哪儿？", "They live in Chengdu.", "他们住在成都。"),
            ("Do you visit them often?", "你常去看他们吗？", "Every month.", "每个月都去。"),
            ("What's your hometown like?", "你家乡怎么样？", "It's a quiet place.", "是个安静的地方。"),
            ("I've never been there.", "我没去过那里。", "You should visit sometime.", "你应该找时间去。"),
            ("What's the best time to go?", "最好什么时候去？", "In spring.", "春天。"),
            ("Is it expensive?", "贵吗？", "Not too bad.", "还行。"),
            ("What should I see there?", "那里有什么好看的？", "The old town is beautiful.", "老城很美。"),
            ("What's your favorite food?", "你最喜欢吃什么？", "I love hot pot.", "我爱吃火锅。"),
            ("Have you tried it?", "你吃过吗？", "Yes, many times.", "吃过很多次。"),
            ("It's a little spicy.", "有点辣。", "I like spicy food.", "我喜欢吃辣。"),
            ("What's your favorite season?", "你最喜欢哪个季节？", "I like autumn.", "我喜欢秋天。"),
            ("Why do you like it?", "为什么喜欢？", "The weather is cool.", "天气凉快。"),
            ("I prefer spring.", "我更喜欢春天。", "Both are nice.", "两个都好。"),
            ("Do you like rainy days?", "你喜欢下雨天吗？", "Not really.", "不太喜欢。"),
            ("What's your favorite color?", "你最喜欢什么颜色？", "I like blue.", "我喜欢蓝色。"),
            ("That's a nice color.", "这个颜色很好看。", "I think so too.", "我也觉得。"),
            ("Do you like dogs or cats?", "你喜欢狗还是猫？", "I like both.", "都喜欢。"),
            ("What makes you happy?", "什么让你开心？", "Time with friends.", "和朋友在一起。"),
            ("What do you do when you're stressed?", "压力大时你做什么？", "I listen to music.", "我听音乐。"),
            ("That sounds relaxing.", "听起来很放松。", "It really helps.", "真的有用。"),
            ("You look happy today.", "你今天看起来很开心。", "I got good news.", "我有个好消息。"),
            ("What happened?", "发生什么了？", "I passed my exam.", "我考试通过了。"),
            ("That's wonderful!", "太好了！", "I'm really glad.", "我真的很开心。"),
        ],
    },
    {
        "id": "chat-04-repair",
        "title": "聊天 04 · 聊下去与救场",
        "subtitle": "没听清、没听懂、接话、收尾：不让聊天卡住",
        "level": "A2",
        "accent": "purple",
        "pairs": [
            ("Sorry, what did you say?", "抱歉，你说什么？", "I said we should meet at six.", "我说我们六点见。"),
            ("Could you say that again?", "你能再说一遍吗？", "Sure, I'll repeat it.", "好，我重复一遍。"),
            ("Could you speak more slowly?", "你能说慢一点吗？", "Of course, I'll slow down.", "当然，我说慢点。"),
            ("Can you write it down?", "你能写下来吗？", "Sure, here is a pen.", "可以，给你笔。"),
            ("What does busy mean?", "busy 是什么意思？", "It means not free.", "意思是没空。"),
            ("Is this right?", "这样对吗？", "Almost, try again.", "差不多，再试一次。"),
            ("Can you give me an example?", "你能举个例子吗？", "Sure, listen.", "可以，你听。"),
            ("I'm not sure I understand.", "我不太确定自己懂了。", "Let me explain.", "我解释一下。"),
            ("Do you mean this one?", "你是指这个吗？", "Yes, exactly.", "对，就是。"),
            ("What do you mean?", "你什么意思？", "I mean this one.", "我是说这个。"),
            ("Let me rephrase that.", "我换个说法。", "Please do.", "你说吧。"),
            ("That's not what I meant.", "我不是那个意思。", "Sorry, my mistake.", "抱歉，是我弄错了。"),
            ("I think we misunderstood each other.", "我觉得我们误会彼此了。", "Maybe we did.", "也许是。"),
            ("Let's start again.", "我们重新开始吧。", "Good idea.", "好主意。"),
            ("Where were we?", "我们说到哪儿了？", "We were talking about the trip.", "我们在聊旅行。"),
            ("Anyway, what were you saying?", "对了，你刚才说什么？", "I was saying I went to Yunnan.", "我刚说我去了云南。"),
            ("Sorry to interrupt.", "抱歉打断一下。", "It's fine, really.", "没关系，真的。"),
            ("Go on, please.", "请继续。", "Thanks for listening.", "谢谢你在听。"),
            ("That reminds me of something.", "这让我想起一件事。", "What is it?", "什么事？"),
            ("Speaking of food, have you eaten?", "说到吃的，你吃了吗？", "Not yet.", "还没。"),
            ("By the way, how's your family?", "对了，你家人怎么样？", "They're all fine.", "他们都挺好。"),
            ("On a different note, do you have time tomorrow?", "换个话题，你明天有空吗？", "Yes, after lunch.", "有，午饭后。"),
            ("I'm not sure about that.", "这个我不太确定。", "That's fair.", "可以理解。"),
            ("I see your point.", "我明白你的意思。", "Thanks for understanding.", "谢谢你理解。"),
            ("I agree with you.", "我同意你。", "I'm glad you do.", "很高兴你同意。"),
            ("I don't quite agree.", "我不太同意。", "Why not?", "为什么？"),
            ("Maybe you're right.", "也许你说得对。", "Let's think about it.", "我们想想吧。"),
            ("That makes sense.", "有道理。", "I thought so too.", "我也这么想。"),
            ("It depends.", "看情况。", "On what?", "看什么？"),
            ("It's hard to say.", "很难说。", "I know what you mean.", "我懂你的意思。"),
            ("In my opinion, it's worth trying.", "我觉得值得一试。", "I'll think about it.", "我考虑一下。"),
            ("What do you think?", "你觉得呢？", "I think it's a good idea.", "我觉得是个好主意。"),
            ("How do you feel about it?", "你感觉怎么样？", "I feel excited.", "我很兴奋。"),
            ("Are you sure?", "你确定吗？", "Yes, I'm sure.", "确定。"),
            ("Are you serious?", "你说真的吗？", "I'm not joking.", "我没开玩笑。"),
            ("That sounds great.", "听起来很棒。", "I'm looking forward to it.", "我很期待。"),
            ("That sounds difficult.", "听起来很难。", "It's not that bad.", "没那么糟。"),
            ("I'm a little worried.", "我有点担心。", "Don't worry too much.", "别太担心。"),
            ("Don't give up.", "别放弃。", "I'll try my best.", "我会尽力。"),
            ("You can do it.", "你能做到。", "Thank you for saying that.", "谢谢你这么说。"),
            ("I made a mistake.", "我犯了个错。", "We all do.", "我们都会。"),
            ("It's not your fault.", "不是你的错。", "Thanks for being kind.", "谢谢你这么好。"),
            ("I'm sorry about that.", "那件事我很抱歉。", "It's already forgotten.", "已经过去了。"),
            ("No problem at all.", "完全没问题。", "You're very kind.", "你真好。"),
            ("Thanks for your help.", "谢谢你的帮助。", "Anytime.", "随时。"),
            ("I owe you one.", "我欠你一个人情。", "Don't mention it.", "别客气。"),
            ("Let's keep in touch.", "我们保持联系。", "Sure, send me a message.", "好，给我发消息。"),
            ("I'll text you later.", "我晚点给你发消息。", "I'll wait for it.", "我等你。"),
            ("It was nice talking to you.", "跟你聊天很开心。", "Same here.", "我也一样。"),
            ("I should go now.", "我该走了。", "So soon?", "这么快？"),
            ("I have to get going.", "我得走了。", "Okay, take care.", "好，保重。"),
            ("Let's talk again soon.", "我们很快再聊。", "I'd like that.", "我很愿意。"),
            ("Say hello to your family for me.", "替我向你的家人问好。", "I will.", "我会的。"),
            ("Have a safe trip home.", "回家路上小心。", "Thanks, I'll be careful.", "谢谢，我会小心。"),
            ("See you next time.", "下次见。", "Until next time.", "下次见。"),
            ("I enjoyed our talk.", "我聊得很开心。", "I enjoyed it too.", "我也很开心。"),
            ("We should do this again.", "我们应该再聚。", "Count me in.", "算我一个。"),
            ("Thank you for listening.", "谢谢你听我说。", "Glad to help.", "很高兴能帮上忙。"),
            ("Take care of yourself.", "照顾好自己。", "I will. You too.", "我会的，你也是。"),
            ("Good night, sleep well.", "晚安，睡个好觉。", "Sweet dreams.", "做个好梦。"),
        ],
    },
    {
        "id": "chat-05-life",
        "title": "聊天 05 · 生活小对话",
        "subtitle": "吃饭、打车、买票、看病：出门办事也能开口",
        "level": "A1",
        "accent": "yellow",
        "pairs": [
            ("Do you have a table for two?", "有两人桌吗？", "Yes, this way.", "有，这边请。"),
            ("Can I see the menu?", "我可以看菜单吗？", "Here it is.", "给你。"),
            ("What's today's special?", "今天的特餐是什么？", "It's chicken soup.", "是鸡汤。"),
            ("I'll have that.", "我要那个。", "Would you like rice?", "要米饭吗？"),
            ("Rice, please.", "要米饭，谢谢。", "Anything to drink?", "喝点什么？"),
            ("Just water, thanks.", "就水，谢谢。", "Coming right up.", "马上来。"),
            ("This is delicious.", "这个很好吃。", "I'm glad you like it.", "很高兴你喜欢。"),
            ("Could I have the bill?", "可以买单吗？", "Of course, just a moment.", "当然，稍等。"),
            ("Can I pay by phone?", "可以手机支付吗？", "Yes, we take mobile pay.", "可以，我们支持手机支付。"),
            ("Keep the change.", "不用找零了。", "Thanks a lot.", "太谢谢了。"),
            ("I'd like a taxi.", "我想叫辆出租车。", "Where are you going?", "你去哪儿？"),
            ("To the airport, please.", "去机场，谢谢。", "It takes about thirty minutes.", "大约三十分钟。"),
            ("How much will it cost?", "要多少钱？", "About fifty yuan.", "大约五十块。"),
            ("Can you stop here?", "可以停这儿吗？", "Right here is fine.", "就这儿停吧。"),
            ("Thank you, driver.", "谢谢你，师傅。", "Have a good day.", "祝你今天愉快。"),
            ("I'd like to buy a ticket.", "我想买张票。", "Where to?", "去哪儿？"),
            ("One ticket to Beijing, please.", "一张去北京的票，谢谢。", "That's two hundred yuan.", "两百块。"),
            ("When does the train leave?", "火车几点开？", "At nine thirty.", "九点半。"),
            ("Which platform?", "哪个站台？", "Platform five.", "五号站台。"),
            ("Is it a direct train?", "是直达车吗？", "Yes, no changes needed.", "是，不用换乘。"),
            ("I'd like to send this package.", "我想寄这个包裹。", "How much does it weigh?", "它有多重？"),
            ("It's two kilos.", "两公斤。", "That's twenty yuan.", "二十块。"),
            ("Do you need a receipt?", "需要收据吗？", "Yes, I need one.", "要，我需要一张。"),
            ("How long will it take?", "要多久？", "About three days.", "大约三天。"),
            ("I'd like to open an account.", "我想开个账户。", "Please fill in this form.", "请填这张表。"),
            ("Can I use my passport?", "我可以用护照吗？", "Yes, that's fine.", "可以。"),
            ("What's the exchange rate?", "汇率是多少？", "It's on the board.", "牌子上有。"),
            ("I need some cash.", "我需要取点现金。", "How much would you like?", "你要取多少？"),
            ("I'd like to see a doctor.", "我想看医生。", "Do you have an appointment?", "你有预约吗？"),
            ("No, I don't.", "没有。", "Please wait here.", "请在这儿等。"),
            ("I have a headache.", "我头疼。", "How long have you had it?", "疼多久了？"),
            ("Since this morning.", "从早上开始。", "I'll give you some medicine.", "我给你开点药。"),
            ("I need to buy medicine.", "我要买药。", "Do you have a prescription?", "你有处方吗？"),
            ("Yes, here it is.", "有，在这儿。", "Take one pill after meals.", "饭后吃一片。"),
            ("Is there a pharmacy near here?", "附近有药店吗？", "It's across the street.", "在街对面。"),
            ("I lost my phone.", "我手机丢了。", "When did you last see it?", "你最后一次看到是什么时候？"),
            ("About an hour ago.", "大约一小时前。", "Let's look around.", "我们找找。"),
            ("I left my bag on the bus.", "我把包落在公交车上了。", "What does it look like?", "它长什么样？"),
            ("It's black and small.", "黑色，小小的。", "I'll call the bus company.", "我给公交公司打电话。"),
            ("Someone took my wallet.", "有人拿走了我的钱包。", "That's terrible.", "太糟糕了。"),
            ("I need to call the police.", "我需要报警。", "I can help you.", "我可以帮你。"),
            ("Can I use your phone?", "可以用你的手机吗？", "Sure, here it is.", "可以，给你。"),
            ("I'm locked out.", "我被锁在外面了。", "Do you have a key?", "你有钥匙吗？"),
            ("No, I lost it.", "没有，我丢了。", "I'll call the manager.", "我给经理打电话。"),
            ("The elevator isn't working.", "电梯坏了。", "I'll report it.", "我去报修。"),
            ("When will it be fixed?", "什么时候能修好？", "Later today.", "今天晚些时候。"),
            ("The Wi-Fi isn't working.", "无线网坏了。", "Try restarting it.", "试试重启。"),
            ("That worked, thanks.", "好了，谢谢。", "Glad it helped.", "很高兴帮上忙。"),
            ("Could you turn down the music?", "可以把音乐调小吗？", "Sure, sorry about that.", "当然，抱歉。"),
            ("Could you open the window?", "可以开窗吗？", "I'll open it now.", "我现在打开。"),
            ("It's a little loud.", "有点吵。", "I'll close the door.", "我把门关上。"),
            ("It's very quiet here.", "这里很安静。", "It's peaceful.", "很清静。"),
            ("Is this seat taken?", "这个座位有人吗？", "No, go ahead.", "没人，坐吧。"),
            ("Do you mind if I join you?", "我可以坐这儿吗？", "Not at all.", "当然可以。"),
            ("It's a nice day, isn't it?", "今天天气不错，是吧？", "It really is.", "确实不错。"),
            ("Looks like it might rain.", "看起来要下雨。", "I hope not.", "希望别下。"),
            ("The city is beautiful at night.", "这座城市晚上很美。", "It really is beautiful.", "确实很美。"),
            ("I love this neighborhood.", "我喜欢这个街区。", "I feel the same.", "我也这么觉得。"),
            ("Let's grab a coffee sometime.", "我们找时间喝杯咖啡吧。", "I'd love to.", "我很愿意。"),
            ("I'll see you around.", "回头见。", "Take care.", "保重。"),
        ],
    },
]


def normalize(text: str) -> str:
    return A.word_key(text)


SOCIAL_HINT = {
    "hi!": "打招呼：朋友之间最随意的一句。",
    "hey!": "打招呼：比 Hi 更轻松，熟人常用。",
    "good morning.": "上午见面打招呼；对方可以回 Morning!",
    "morning!": "上午的简短回应，熟人之间很自然。",
    "good night.": "睡前道别；也可以说 Sleep well.",
    "thank you.": "道谢；对方常回 You're welcome.",
    "sorry.": "道歉；对方常回 That's okay.",
    "excuse me.": "礼貌开头：打扰一下、借过、叫住别人。",
    "congratulations!": "祝贺对方；对方常回 Thank you.",
    "happy birthday!": "生日祝福；对方常回 Thanks for remembering.",
    "good luck!": "祝好运；对方常回 Thanks.",
    "long time no see.": "很久没见；对方常回 Good to see you.",
    "how's it going?": "问近况；回答 Pretty good 就很自然。",
    "what's new?": "问有没有新鲜事；回答 Nothing much 很常用。",
    "have a nice day.": "分别时的祝福；对方常回 You too.",
    "have a good weekend.": "周末前的祝福；对方常回 Same to you.",
}


def chat_hint(en: str, is_answer: bool) -> str:
    low = en.strip().lower()
    if low in SOCIAL_HINT:
        return SOCIAL_HINT[low]
    question = en.rstrip().endswith("?")
    if is_answer:
        if question:
            return "反问：" + A.hint(en)
        if low.startswith(("yes", "no", "sure", "of course", "okay", "great", "thanks", "sorry", "not really", "i'm sorry", "i'd love", "anytime", "my pleasure", "glad", "same here", "sweet dreams", "take care", "it's fine", "right here", "one moment", "certainly", "here", "that's", "no problem", "not at all", "i see", "i understand")):
            return "回应：先给态度，再补一句信息。"
        return "回应：" + A.hint(en)
    if question:
        return "提问：" + A.hint(en)
    if low.startswith("let's"):
        return "提议：Let's + 动词原形，表示一起做某事。"
    if low.startswith("i'd like"):
        return "礼貌请求：I'd like + 名词，我想要……"
    return "开场：先给一句短陈述，再补充细节。"


def build_sentence(en: str, zh: str, is_answer: bool, hint: str | None = None) -> str:
    return f"{en}|{zh}|{hint or chat_hint(en, is_answer)}"


def main() -> None:
    source = json.loads(SOURCE.read_text(encoding="utf-8"))
    decks = [d for d in source["decks"] if not d["id"].startswith("chat-")]
    old_keys = {}
    for d in decks:
        for item in d["sentences"]:
            old_keys[normalize(item.split("|")[0])] = d["id"]

    curated_keys = set()
    for deck in DECKS:
        for q, _, a, _ in deck["pairs"]:
            for en in (q, a):
                key = normalize(en)
                if key in curated_keys:
                    raise SystemExit(f"duplicate curated: {en!r} in {deck['id']}")
                curated_keys.add(key)
    new_keys = {}
    existing_dups = []
    for deck in DECKS:
        if len(deck["pairs"]) != 60:
            raise SystemExit(f"{deck['id']} pairs={len(deck['pairs'])}, expected 60")
        sentences = []
        for q, qz, a, az in deck["pairs"]:
            for en, zh, is_answer in ((q, qz, False), (a, az, True)):
                key = normalize(en)
                if key in old_keys:
                    existing_dups.append((en, old_keys[key]))
                if key in new_keys:
                    raise SystemExit(f"duplicate new: {en!r} in {new_keys[key]} and {deck['id']}")
                new_keys[key] = deck["id"]
                sentences.append(build_sentence(en, zh, is_answer))

        extra = chat_patterns.build_lines(
            deck["id"], set(old_keys) | curated_keys | set(new_keys)
        )
        for en, zh, hint in extra:
            key = normalize(en)
            if key in new_keys:
                raise SystemExit(f"duplicate extension: {en!r} in {new_keys[key]} and {deck['id']}")
            new_keys[key] = deck["id"]
            sentences.append(build_sentence(en, zh, False, hint))

        if len(sentences) != 300:
            raise SystemExit(f"{deck['id']} has {len(sentences)} sentences, expected 300")
        decks.append({
            "id": deck["id"],
            "title": deck["title"],
            "subtitle": deck["subtitle"],
            "level": deck["level"],
            "accent": deck["accent"],
            "sentences": sentences,
        })

    source["decks"] = decks
    SOURCE.write_text(json.dumps(source, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"decks={len(decks)}, new_sentences={len(new_keys)}, overlaps={len(existing_dups)}")
    for en, deck_id in existing_dups[:40]:
        print(f"  overlap: {en!r} <- {deck_id}")


if __name__ == "__main__":
    main()
