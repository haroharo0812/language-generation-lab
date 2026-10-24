<?php
// コード生成ラボの補助スクリプト: PHP 本物の字句（PhpToken::tokenize）と、宣言された関数・クラスを JSON で書き出す。
// 使い方: php -n phphelper.php main.php
$source = file_get_contents($argv[1]);
$out = ['version' => PHP_VERSION, 'tokens' => [], 'ast' => null, 'symbols' => [], 'error' => null];

try {
    $tokens = PhpToken::tokenize($source, TOKEN_PARSE);
} catch (ParseError $e) {
    $out['error'] = ['msg' => $e->getMessage(), 'line' => $e->getLine()];
    $tokens = PhpToken::tokenize($source);
}

foreach ($tokens as $token) {
    // 列は、その字句の直前の改行からの文字数で数える
    $before = substr($source, 0, $token->pos);
    $newline = strrpos($before, "\n");
    $column = preg_match_all('/./us', $newline === false ? $before : substr($before, $newline + 1)) + 1;
    $out['tokens'][] = [$token->getTokenName(), $token->text, $token->line, $column];
}

// 宣言（関数・クラス・メソッド）を字句の並びから拾う。中身の型はコンパイル後の opcode で見る
$count = count($tokens);
for ($i = 0; $i < $count; $i++) {
    $t = $tokens[$i];
    if ($t->is([T_FUNCTION, T_CLASS, T_INTERFACE, T_TRAIT, T_ENUM])) {
        for ($j = $i + 1; $j < $count && $tokens[$j]->isIgnorable(); $j++) {
        }
        if ($j < $count && $tokens[$j]->is(T_STRING)) {
            $kind = ['T_FUNCTION' => '関数', 'T_CLASS' => 'クラス', 'T_INTERFACE' => 'インターフェース', 'T_TRAIT' => 'トレイト', 'T_ENUM' => '列挙型'][$t->getTokenName()];
            $out['symbols'][] = "{$t->line} 行: {$kind} {$tokens[$j]->text}";
        }
    } elseif ($t->is(T_VARIABLE)) {
        $out['symbols'][] = "{$t->line} 行: 変数 {$t->text}";
    }
}

$out['symbols'] = array_values(array_unique($out['symbols']));
echo json_encode($out, JSON_UNESCAPED_UNICODE | JSON_INVALID_UTF8_SUBSTITUTE), "\n";
