# コード生成ラボの補助スクリプト: Ruby 本物の字句・構文木（Prism）と、スコープごとの局所変数を JSON で書き出す。
# 使い方: ruby -E UTF-8:UTF-8 rbhelper.rb main.rb
require "prism"
require "json"

$stdout.set_encoding("UTF-8")
source = File.read(ARGV[0], encoding: "UTF-8")
out = { "version" => "#{RUBY_VERSION}（Prism #{Prism::VERSION}）", "tokens" => [], "ast" => nil, "symbols" => [], "error" => nil }

Prism.lex(source).value.each do |token, _state|
  next if token.type == :EOF
  out["tokens"] << [token.type.to_s, token.value, token.location.start_line, token.location.start_column + 1]
end

result = Prism.parse(source)
unless result.errors.empty?
  error = result.errors.first
  out["error"] = { "msg" => error.message, "line" => error.location.start_line }
end

def label(node)
  case node
  when Prism::IntegerNode, Prism::FloatNode then node.value.to_s
  when Prism::StringNode then node.unescaped.inspect[0, 60]
  when Prism::SymbolNode then ":#{node.unescaped}"
  else
    if node.respond_to?(:name) && node.name
      node.name.to_s
    elsif node.respond_to?(:operator) && node.operator
      node.operator.to_s
    else
      ""
    end
  end
end

def walk(node)
  {
    "k" => node.class.name.sub("Prism::", ""),
    "l" => label(node),
    "s" => node.location.start_line,
    "e" => node.location.end_line,
    "c" => node.compact_child_nodes.map { |child| walk(child) }
  }
end

# スコープ（プログラム全体・メソッド・ブロック・クラス）ごとに、Prism が数えた局所変数を書き出す
def scopes(node, list)
  kind = case node
         when Prism::ProgramNode then "プログラム全体"
         when Prism::DefNode then "メソッド #{node.name}"
         when Prism::BlockNode then "ブロック"
         when Prism::LambdaNode then "ラムダ"
         when Prism::ClassNode then "クラス #{node.constant_path.slice}"
         when Prism::ModuleNode then "モジュール #{node.constant_path.slice}"
         end
  if kind
    locals = node.locals.empty? ? "（なし）" : node.locals.join(", ")
    list << "#{node.location.start_line} 行: #{kind} の局所変数 #{locals}"
  end
  node.compact_child_nodes.each { |child| scopes(child, list) }
end

out["ast"] = walk(result.value)
scopes(result.value, out["symbols"])
puts JSON.generate(out)
