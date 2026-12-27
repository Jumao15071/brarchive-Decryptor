package org.bedrockarchive.mobile;
import java.util.*;
public class DetectTest {
    static void expect(String name,String result,String... versions){
        List<Batch.Item> files=new ArrayList<>();
        for(String v:versions) files.add(new Batch.Item("behavior_packs/vanilla_"+v+"/manifest.json",()->null));
        if(!Objects.equals(result,Schemas.detect(name,files)))throw new AssertionError(name);
    }
    public static void main(String[] args){
        expect("game.zip","1.26.70","1.26.0","1.26.70");
        expect("game-1.26.60.zip",null,"1.26.0","1.26.70");
        expect("game-1.27.0.22.zip",null,"1.26.0","1.26.70");
        expect("game-1.26.70.9.zip","1.26.70","1.26.0","1.26.70");
        expect("death.json",null);
        expect("preview.zip",null);
        expect("1.27.0.zip",null);
        expect("1.27.0.22.zip","1.27.0-preview");
        expect("game-1.26.70.3.zip","1.26.70");
        expect("game-1.26.51.1.zip","1.26.50");
        expect("1.26.70-1.26.60.zip",null);
        System.out.println("PASS Android auto and manual cases");
    }
}
