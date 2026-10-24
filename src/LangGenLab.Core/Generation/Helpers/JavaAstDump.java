import com.sun.source.tree.*;
import com.sun.source.util.*;
import javax.tools.*;
import java.nio.charset.StandardCharsets;
import java.util.List;

/**
 * javac 本物の構文木（com.sun.source.tree）を、1 行 1 ノードで書き出す（コード生成ラボの補助プログラム）。
 * 出力: 深さ TAB 種類 TAB 開始行 TAB 終了行 TAB ラベル
 */
public class JavaAstDump {
    public static void main(String[] args) throws Exception {
        System.setOut(new java.io.PrintStream(new java.io.FileOutputStream(java.io.FileDescriptor.out), true, StandardCharsets.UTF_8));
        JavaCompiler compiler = ToolProvider.getSystemJavaCompiler();
        StandardJavaFileManager files = compiler.getStandardFileManager(null, null, StandardCharsets.UTF_8);
        JavacTask task = (JavacTask) compiler.getTask(null, files, d -> { }, List.of("-proc:none"), null, files.getJavaFileObjects(args[0]));
        SourcePositions positions = Trees.instance(task).getSourcePositions();
        for (CompilationUnitTree unit : task.parse()) {
            LineMap lines = unit.getLineMap();
            new TreeScanner<Void, Integer>() {
                @Override
                public Void scan(Tree tree, Integer depth) {
                    if (tree == null) {
                        return null;
                    }
                    long start = positions.getStartPosition(unit, tree);
                    long end = positions.getEndPosition(unit, tree);
                    long startLine = start >= 0 ? lines.getLineNumber(start) : -1;
                    long endLine = end >= 0 ? lines.getLineNumber(end) : startLine;
                    System.out.println(depth + "\t" + tree.getKind() + "\t" + startLine + "\t" + endLine + "\t" + label(tree));
                    return super.scan(tree, depth + 1);
                }
            }.scan(unit, 0);
        }
    }

    private static String label(Tree tree) {
        String text = switch (tree) {
            case ClassTree c -> c.getSimpleName().toString();
            case MethodTree m -> m.getName().toString();
            case VariableTree v -> v.getName().toString();
            case IdentifierTree i -> i.getName().toString();
            case MemberSelectTree s -> s.getIdentifier().toString();
            case LiteralTree l -> String.valueOf(l.getValue());
            case PrimitiveTypeTree p -> p.getPrimitiveTypeKind().toString().toLowerCase();
            default -> "";
        };
        text = text.replace('\t', ' ').replace('\n', ' ').replace('\r', ' ');
        return text.length() > 60 ? text.substring(0, 60) + "…" : text;
    }
}
