package org.bedrockarchive.mobile;
import java.io.*;
public final class VerifyRules {
    public static void main(String[] args) throws Exception {
        File assets=new File(args[0]),dir=new File(args[1]);
        dir.mkdirs();
        int i=0;
        for(BdsRules item:BdsRules.read(new FileInputStream(new File(assets,"bds.tsv")))){
            if(!item.key.equals(Schemas.VERSIONS[i++]))throw new IOException(item.key);
            File file=new File(dir,item.fileName()),pack=new File(assets,"rules/"+item.key+".gz");
            item.export(new FileInputStream(pack),new FileOutputStream(file));
            Schemas db=Schemas.zip(file),original=Schemas.builtin(new FileInputStream(pack));
            if(!item.build.equals(db.version)||db.count!=original.count)throw new IOException(item.key+" "+db.version+" "+db.count);
            System.out.println("PASS "+db.version+" "+db.count);
        }
        if(i!=Schemas.VERSIONS.length)throw new IOException("missing releases");
    }
}
