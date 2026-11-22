namespace SmartInventoryArrange;
// Exact 0.46D IDs verified from native ItemConditionList factories. Lower rank is better.
public static class SemanticConditions
{
    public static int? Rank(string category,string id)=>category switch
    {
        "CATEGORY_INGOT_PURITY"=>Index(id,RankValues0),
        "CATEGORY_FRESHNESS"=>Index(id,RankValues1),
        "CATEGORY_EQUIPMENT_CONDITION"=>Index(id,RankValues2),
        "CATEGORY_CHEMICAL_PURITY"=>Index(id,RankValues3),
        "CATEGORY_EXPIRED"=>Index(id,RankValues4),
        "CATEGORY_OPEN_BOX"=>Index(id,RankValues5),
        "CATEGORY_RUSTED"=>Index(id,RankValues6),
        "CATEGORY_DENTED"=>Index(id,RankValues7),
        "CATEGORY_REPLICA"=>Index(id,RankValues8),
        "CATEGORY_GENUINE_CIGARETTE"=>Index(id,RankValues9),
        "CATEGORY_GENUINE_STAMP"=>Index(id,RankValues10),
        "CATEGORY_GENUINE_INJECTOR"=>id=="genuineInjector"?0:id is "counterfeitInjector" or "expiredInjector" or "unusableInjector"?1:null,
        _=>null
    };
    private static readonly string[] RankValues0={"INGOT_PURITY_PERFECT","INGOT_PURITY_VERY_HIGH","INGOT_PURITY_HIGH","INGOT_PURITY_FAIR","INGOT_PURITY_LOW","INGOT_PURITY_VERY_LOW"};
    private static readonly string[] RankValues1={"very_fresh","fresh","stale","spoiled"};
    private static readonly string[] RankValues2={"equipment_condition_new","equipment_condition_excellent","equipment_condition_good","equipment_condition_fair","equipment_condition_poor"};
    private static readonly string[] RankValues3={"lab_pure","pharma_grade","near_pharma","street_standard","cut_product","junk_grade","starch_grade"};
    private static readonly string[] RankValues4={"non_expired","expired"};
    private static readonly string[] RankValues5={"factory_sealed","open_box"};
    private static readonly string[] RankValues6={"rust_free","rusted"};
    private static readonly string[] RankValues7={"non_dented","dented"};
    private static readonly string[] RankValues8={"non_replica","replica"};
    private static readonly string[] RankValues9={"genuineCigarette","counterfeitCigarette"};
    private static readonly string[] RankValues10={"genuineStamp","counterfeitStamp"};
    private static int? Index(string id,string[] values){int k=Array.IndexOf(values,id);return k<0?null:k;}
    public static bool Relevant(string category)=>category is "CATEGORY_INGOT_PURITY" or "CATEGORY_WATER_PURITY" or "CATEGORY_FRESHNESS" or "CATEGORY_EQUIPMENT_CONDITION" or "CATEGORY_CHEMICAL_PURITY" or "CATEGORY_EXPIRED" or "CATEGORY_OPEN_BOX" or "CATEGORY_RUSTED" or "CATEGORY_DENTED" or "CATEGORY_REPLICA" or "CATEGORY_GENUINE_CIGARETTE" or "CATEGORY_GENUINE_STAMP" or "CATEGORY_GENUINE_INJECTOR" or "CATEGORY_WINE_QUALITY";
}
