using System;
using System.Text;

//正文内联条件的表达式解析与求值：{条件}["条件为真时显示的文本"]
//条件为真 → 只保留 [] 里的文字；为假 → 整段去掉；语法错 → 调用方把整段原样保留。
//条件里可以写：
//  flag（裸 flagID，或 flag.flagID）
//  数值名 / 数值名.max（上限）/ 数值名%（当前占上限的百分比）
//  投骰变量、gold
//  装备槽位（裸槽位ID：该部位有装备=1，没穿=0）
//  equip.槽位ID == "equipID"（该部位当前穿着的装备ID，忽略大小写；空槽位算空字符串）
//比较符：== != < <= > >=；逻辑：&& || !；括号。不支持字符串普通比较，字符串只用于装备ID。
public sealed class storyConditionExpr
{
    //条件求值时的取值入口，由 storyEngine 提供
    public interface IValueSource
    {
        bool TryGetFlag(string name, out bool value);

        //数值名、数值名.max、数值名%、投骰变量、gold、装备槽位（有穿1/没穿0）
        bool TryGetNumber(string name, out int value);

        //装备槽位当前穿着的 equipID，没穿时返回空字符串
        bool TryGetEquip(string slotID, out string equipID);
    }

    private enum TokenType
    {
        End,
        LParen,
        RParen,
        Not,
        And,
        Or,
        Eq,
        Ne,
        Lt,
        Le,
        Gt,
        Ge,
        Number,
        Text,
        Name
    }

    private struct Token
    {
        public TokenType type;
        public int number;
        public string text;
    }

    private struct Value
    {
        public bool isText;
        public int number;
        public string text;
    }

    private abstract class BoolExpr
    {
        public abstract bool Eval(IValueSource source, out bool valid);

        //没登记或类型对不上的原因，拼进调用方的警告里
        public abstract string Describe();
    }

    private abstract class ValueExpr
    {
        public abstract bool Eval(IValueSource source, out Value value, out bool valid);

        //没登记或类型对不上的原因，拼进调用方的警告里
        public abstract string Describe();
    }

    private sealed class OrExpr : BoolExpr
    {
        private readonly BoolExpr left;
        private readonly BoolExpr right;

        public OrExpr(BoolExpr left, BoolExpr right)
        {
            this.left = left;
            this.right = right;
        }

        public override string Describe()
        {
            return "(" + left.Describe() + " || " + right.Describe() + ")";
        }

        public override bool Eval(IValueSource source, out bool valid)
        {
            bool leftValid;
            bool leftValue = left.Eval(source, out leftValid);
            if (!leftValid)
            {
                valid = false;
                return false;
            }
            if (leftValue)
            {
                valid = true;
                return true;
            }
            return right.Eval(source, out valid);
        }
    }

    private sealed class AndExpr : BoolExpr
    {
        private readonly BoolExpr left;
        private readonly BoolExpr right;

        public AndExpr(BoolExpr left, BoolExpr right)
        {
            this.left = left;
            this.right = right;
        }

        public override string Describe()
        {
            return "(" + left.Describe() + " && " + right.Describe() + ")";
        }

        public override bool Eval(IValueSource source, out bool valid)
        {
            bool leftValid;
            bool leftValue = left.Eval(source, out leftValid);
            if (!leftValid)
            {
                valid = false;
                return false;
            }
            if (!leftValue)
            {
                valid = true;
                return false;
            }
            return right.Eval(source, out valid);
        }
    }

    private sealed class NotExpr : BoolExpr
    {
        private readonly BoolExpr operand;

        public NotExpr(BoolExpr operand)
        {
            this.operand = operand;
        }

        public override string Describe()
        {
            return "!" + operand.Describe();
        }

        public override bool Eval(IValueSource source, out bool valid)
        {
            bool result = operand.Eval(source, out valid);
            return valid && !result;
        }
    }

    //单个值当布尔用：数值非0、字符串非空算真（flag / 槽位 都是 0/1）
    private sealed class TruthyExpr : BoolExpr
    {
        private readonly ValueExpr operand;

        public TruthyExpr(ValueExpr operand)
        {
            this.operand = operand;
        }

        public override string Describe()
        {
            return operand.Describe();
        }

        public override bool Eval(IValueSource source, out bool valid)
        {
            Value value;
            if (!operand.Eval(source, out value, out valid)) return false;
            if (!valid) return false;
            return value.isText ? !string.IsNullOrEmpty(value.text) : value.number != 0;
        }
    }

    private sealed class CompareExpr : BoolExpr
    {
        private readonly ValueExpr left;
        private readonly ValueExpr right;
        private readonly TokenType op;

        public CompareExpr(ValueExpr left, ValueExpr right, TokenType op)
        {
            this.left = left;
            this.right = right;
            this.op = op;
        }

        public override string Describe()
        {
            return left.Describe() + " " + compareSymbol(op) + " " + right.Describe();
        }

        //比较符的原文，只给报错说明用
        private static string compareSymbol(TokenType type)
        {
            if (type == TokenType.Eq) return "==";
            if (type == TokenType.Ne) return "!=";
            if (type == TokenType.Lt) return "<";
            if (type == TokenType.Le) return "<=";
            if (type == TokenType.Gt) return ">";
            if (type == TokenType.Ge) return ">=";
            return "?";
        }

        public override bool Eval(IValueSource source, out bool valid)
        {
            Value leftValue;
            if (!left.Eval(source, out leftValue, out valid)) return false;
            if (!valid) return false;

            Value rightValue;
            if (!right.Eval(source, out rightValue, out valid)) return false;
            if (!valid) return false;

            bool result;
            if (!compare(leftValue, rightValue, out result))
            {
                //类型对不上（比如数值和装备ID比较），按求值失败处理
                valid = false;
                return false;
            }
            valid = true;
            return result;
        }

        private bool compare(Value leftValue, Value rightValue, out bool result)
        {
            result = false;

            //字符串只支持 == / !=，用于装备ID比较（忽略大小写）
            if (leftValue.isText || rightValue.isText)
            {
                if (!leftValue.isText || !rightValue.isText) return false;
                bool same = string.Equals(leftValue.text, rightValue.text, StringComparison.OrdinalIgnoreCase);
                if (op == TokenType.Eq)
                {
                    result = same;
                    return true;
                }
                if (op == TokenType.Ne)
                {
                    result = !same;
                    return true;
                }
                return false;
            }

            switch (op)
            {
                case TokenType.Eq:
                    result = leftValue.number == rightValue.number;
                    return true;
                case TokenType.Ne:
                    result = leftValue.number != rightValue.number;
                    return true;
                case TokenType.Gt:
                    result = leftValue.number > rightValue.number;
                    return true;
                case TokenType.Ge:
                    result = leftValue.number >= rightValue.number;
                    return true;
                case TokenType.Lt:
                    result = leftValue.number < rightValue.number;
                    return true;
                case TokenType.Le:
                    result = leftValue.number <= rightValue.number;
                    return true;
                default:
                    return false;
            }
        }
    }

    private sealed class NumberExpr : ValueExpr
    {
        private readonly int number;

        public NumberExpr(int number)
        {
            this.number = number;
        }

        public override string Describe()
        {
            return number.ToString();
        }

        public override bool Eval(IValueSource source, out Value value, out bool valid)
        {
            value = new Value { number = number };
            valid = true;
            return true;
        }
    }

    private sealed class TextExpr : ValueExpr
    {
        private readonly string text;

        public TextExpr(string text)
        {
            this.text = text ?? "";
        }

        public override string Describe()
        {
            return "\"" + text + "\"";
        }

        public override bool Eval(IValueSource source, out Value value, out bool valid)
        {
            value = new Value { isText = true, text = text };
            valid = true;
            return true;
        }
    }

    private sealed class NameExpr : ValueExpr
    {
        private readonly string name;

        public NameExpr(string name)
        {
            this.name = name ?? "";
        }

        public override string Describe()
        {
            return name;
        }

        public override bool Eval(IValueSource source, out Value value, out bool valid)
        {
            value = new Value();
            valid = false;

            //equip.槽位ID：拿当前穿着的装备ID，用来和字符串比较
            if (name.StartsWith("equip.", StringComparison.OrdinalIgnoreCase))
            {
                string slotID = name.Substring("equip.".Length).Trim();
                string equipID;
                if (!source.TryGetEquip(slotID, out equipID)) return false;
                value = new Value { isText = true, text = equipID ?? "" };
                valid = true;
                return true;
            }

            bool flagOn;
            if (source.TryGetFlag(name, out flagOn))
            {
                value = new Value { number = flagOn ? 1 : 0 };
                valid = true;
                return true;
            }

            int number;
            if (source.TryGetNumber(name, out number))
            {
                value = new Value { number = number };
                valid = true;
                return true;
            }

            return false;
        }
    }

    private sealed class Parser
    {
        private readonly string source;
        private int position;
        private Token token;
        private string error;

        public Parser(string source)
        {
            this.source = source ?? "";
            position = 0;
            token = Next();
        }

        public string Error
        {
            get { return error; }
        }

        public BoolExpr ParseAll()
        {
            BoolExpr root = ParseOr();
            if (root == null) return null;
            if (error != null) return null;
            if (token.type != TokenType.End)
            {
                Fail("位置 " + position + " 附近有多余的内容");
                return null;
            }
            return root;
        }

        private BoolExpr ParseOr()
        {
            BoolExpr left = ParseAnd();
            if (left == null) return null;
            while (token.type == TokenType.Or)
            {
                Advance();
                BoolExpr right = ParseAnd();
                if (right == null) return null;
                left = new OrExpr(left, right);
            }
            return left;
        }

        private BoolExpr ParseAnd()
        {
            BoolExpr left = ParseUnary();
            if (left == null) return null;
            while (token.type == TokenType.And)
            {
                Advance();
                BoolExpr right = ParseUnary();
                if (right == null) return null;
                left = new AndExpr(left, right);
            }
            return left;
        }

        private BoolExpr ParseUnary()
        {
            if (token.type == TokenType.Not)
            {
                Advance();
                BoolExpr operand = ParseUnary();
                return operand == null ? null : new NotExpr(operand);
            }
            return ParsePrimary();
        }

        private BoolExpr ParsePrimary()
        {
            if (token.type == TokenType.LParen)
            {
                Advance();
                BoolExpr inner = ParseOr();
                if (inner == null) return null;
                if (token.type != TokenType.RParen)
                {
                    Fail("少了右括号 )");
                    return null;
                }
                Advance();
                return inner;
            }

            ValueExpr left = ParseValue();
            if (left == null) return null;

            if (isComparison(token.type))
            {
                TokenType op = token.type;
                Advance();
                ValueExpr right = ParseValue();
                if (right == null) return null;
                return new CompareExpr(left, right, op);
            }

            return new TruthyExpr(left);
        }

        private ValueExpr ParseValue()
        {
            if (token.type == TokenType.Number)
            {
                int number = token.number;
                Advance();
                return new NumberExpr(number);
            }
            if (token.type == TokenType.Text)
            {
                string text = token.text;
                Advance();
                return new TextExpr(text);
            }
            if (token.type == TokenType.Name)
            {
                string name = token.text;
                Advance();
                return new NameExpr(name);
            }
            Fail("这里要一个数值、flag、装备槽位或字符串");
            return null;
        }

        private static bool isComparison(TokenType type)
        {
            return type == TokenType.Eq || type == TokenType.Ne ||
                   type == TokenType.Lt || type == TokenType.Le ||
                   type == TokenType.Gt || type == TokenType.Ge;
        }

        private void Advance()
        {
            token = Next();
        }

        private void Fail(string message)
        {
            if (error == null) error = message;
        }

        private Token Next()
        {
            while (position < source.Length && char.IsWhiteSpace(source[position])) position++;
            if (position >= source.Length || error != null)
            {
                return new Token { type = TokenType.End };
            }

            char c = source[position];

            if (c == '(')
            {
                position++;
                return new Token { type = TokenType.LParen, text = "(" };
            }
            if (c == ')')
            {
                position++;
                return new Token { type = TokenType.RParen, text = ")" };
            }
            if (c == '=' && Peek(1) == '=')
            {
                position += 2;
                return new Token { type = TokenType.Eq, text = "==" };
            }
            if (c == '!' && Peek(1) == '=')
            {
                position += 2;
                return new Token { type = TokenType.Ne, text = "!=" };
            }
            if (c == '!')
            {
                position++;
                return new Token { type = TokenType.Not, text = "!" };
            }
            if (c == '&' && Peek(1) == '&')
            {
                position += 2;
                return new Token { type = TokenType.And, text = "&&" };
            }
            if (c == '|' && Peek(1) == '|')
            {
                position += 2;
                return new Token { type = TokenType.Or, text = "||" };
            }
            if (c == '>' && Peek(1) == '=')
            {
                position += 2;
                return new Token { type = TokenType.Ge, text = ">=" };
            }
            if (c == '<' && Peek(1) == '=')
            {
                position += 2;
                return new Token { type = TokenType.Le, text = "<=" };
            }
            if (c == '>')
            {
                position++;
                return new Token { type = TokenType.Gt, text = ">" };
            }
            if (c == '<')
            {
                position++;
                return new Token { type = TokenType.Lt, text = "<" };
            }
            if (c == '"') return ReadText();
            if (char.IsDigit(c)) return ReadNumber();
            if (char.IsLetter(c) || c == '_') return ReadName();

            Fail("不认识的符号：" + c);
            position++;
            return new Token { type = TokenType.End };
        }

        private Token ReadText()
        {
            position++; //跳过开头的双引号

            StringBuilder text = new StringBuilder();
            while (position < source.Length)
            {
                char c = source[position];
                if (c == '\\' && position + 1 < source.Length &&
                    (source[position + 1] == '"' || source[position + 1] == '\\'))
                {
                    text.Append(source[position + 1]);
                    position += 2;
                    continue;
                }
                if (c == '"')
                {
                    position++;
                    return new Token { type = TokenType.Text, text = text.ToString() };
                }
                text.Append(c);
                position++;
            }

            Fail("字符串少了结尾的双引号 \"");
            return new Token { type = TokenType.End };
        }

        private Token ReadNumber()
        {
            int start = position;
            while (position < source.Length && char.IsDigit(source[position])) position++;
            string digits = source.Substring(start, position - start);

            int number;
            if (!int.TryParse(digits, out number))
            {
                Fail("数字太大：" + digits);
                return new Token { type = TokenType.End };
            }
            return new Token { type = TokenType.Number, number = number, text = digits };
        }

        private Token ReadName()
        {
            int start = position;
            while (position < source.Length)
            {
                char c = source[position];
                if (char.IsLetterOrDigit(c) || c == '_' || c == '.' || c == '%')
                {
                    position++;
                    continue;
                }

                //词条ID里会有连字符（high-heel），引擎没有减法运算符，所以名字中间的 - 可以放心读进名字
                if (c == '-' && position > start) position++;
                else break;
            }
            return new Token { type = TokenType.Name, text = source.Substring(start, position - start) };
        }

        private char Peek(int offset)
        {
            int index = position + offset;
            return index < source.Length ? source[index] : '\0';
        }
    }

    private readonly BoolExpr root;

    private storyConditionExpr(BoolExpr root)
    {
        this.root = root;
    }

    //解析条件表达式；失败时返回 null，error 是给作者看的说明
    public static storyConditionExpr Parse(string text, out string error)
    {
        Parser parser = new Parser(text);
        BoolExpr root = parser.ParseAll();
        error = parser.Error;
        if (root == null)
        {
            if (string.IsNullOrWhiteSpace(text)) error = "条件表达式是空的";
            else if (error == null) error = "条件表达式不完整";
            return null;
        }
        return new storyConditionExpr(root);
    }

    //求值；valid=false 表示有未登记/未知的数值或类型对不上，调用方按条件不满足处理
    public bool Evaluate(IValueSource source, out bool valid)
    {
        if (root == null || source == null)
        {
            valid = false;
            return false;
        }
        return root.Eval(source, out valid);
    }

    //条件的规范文字（括号按运算优先级补全），求值失败时写进警告里给作者定位
    public string Describe()
    {
        return root == null ? "" : root.Describe();
    }
}
