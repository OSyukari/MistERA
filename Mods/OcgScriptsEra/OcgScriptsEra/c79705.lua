--神芸淫画 ファインメルト / 神艺淫画 菲茵美特 / Artmage Painting Finmel
local s,id=GetID()
local RACE_MAP={
	{RACE_SPELLCASTER,1},{RACE_DRAGON,2},{RACE_ZOMBIE,3},{RACE_WARRIOR,4},{RACE_MACHINE,5},
	{RACE_BEAST+RACE_BEASTWARRIOR,6},{RACE_WINDBEAST,7},{RACE_SCALED_BEAST,8},{RACE_FIEND,9},{RACE_FAIRY,10},
	{RACE_INSECT,11},{RACE_ELEMENTAL,12},{RACE_PLANT,13},{RACE_PSYCHO,14},{RACE_CYBERSE,15},
}
function s.initial_effect(c)
	--① Activate: SS self as Effect Tuner Monster (Warrior/DARK/Lv7/1500/2400)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.sptg)
	e1:SetOperation(s.spop)
	c:RegisterEffect(e1)
	--② Your Main Phase (Quick Effect): repaint 1 face-up female S/T card (non-Painting) into a Slave Token
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetRange(LOCATION_MZONE)
	e2:SetHintTiming(0,TIMING_MAIN_END)
	e2:SetCountLimit(1,id+100000)
	e2:SetCondition(s.repcon)
	e2:SetTarget(s.reptg)
	e2:SetOperation(s.repop)
	c:RegisterEffect(e2)
	--③ Opponent's Main Phase (Quick Effect): Fusion Summon 1 "Painting" Fusion using your MZone + opponent's SZone
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,2))
	e3:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_FUSION_SUMMON)
	e3:SetType(EFFECT_TYPE_QUICK_O)
	e3:SetCode(EVENT_FREE_CHAIN)
	e3:SetRange(LOCATION_MZONE)
	e3:SetHintTiming(0,TIMING_MAIN_END)
	e3:SetCountLimit(1,id+200000)
	e3:SetCondition(s.fuscon)
	e3:SetTarget(s.fustg)
	e3:SetOperation(s.fusop)
	c:RegisterEffect(e3)
end
function s.canSummon(tp)
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsPlayerCanSpecialSummonMonster(tp,id,SET_ERA_PAINTING,TYPE_MONSTER+TYPE_EFFECT+TYPE_TUNER,1500,2400,7,RACE_WARRIOR,ATTRIBUTE_DARK)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return s.canSummon(tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,e:GetHandler(),1,0,0)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not s.canSummon(tp) then return end
	c:AddMonsterAttribute(TYPE_EFFECT+TYPE_TUNER,ATTRIBUTE_DARK,RACE_WARRIOR,7,1500,2400)
	if Duel.SpecialSummon(c,0,tp,tp,true,false,POS_FACEUP)>0 then
		Era.Trigger(c,"summon",c)
	end
end
function s.slaveCodeFromOrigRace(tc)
	local race=tc:GetOriginalRace()
	for _,m in ipairs(RACE_MAP) do
		if (race&m[1])~=0 then return 100050+m[2] end
	end
	return 100050+17
end
function s.repcon(e,tp,eg,ep,ev,re,r,rp)
	local ph=Duel.GetCurrentPhase()
	return Duel.GetTurnPlayer()==tp and (ph==PHASE_MAIN1 or ph==PHASE_MAIN2)
end
function s.repfilter(tc)
	return tc:IsFaceup() and Era.IsFemale(tc) and not tc:IsSetCard(SET_ERA_PAINTING)
end
function s.reptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.repfilter,tp,LOCATION_SZONE,LOCATION_SZONE,1,nil) end
end
function s.repop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SELECT)
	local tc=Duel.SelectMatchingCard(tp,s.repfilter,tp,LOCATION_SZONE,LOCATION_SZONE,1,1,nil):GetFirst()
	if not tc then return end
	local p=tc:GetControler()
	local wasSeedbed=Era.IsSeedbed(tc)
	local origin,owner=Era.OriginCode(tc),Era.OriginOwner(tc)
	local tokCode=s.slaveCodeFromOrigRace(tc)
	Era.Trigger(c,"repaint",tc,500)
	if Duel.Remove(tc,POS_FACEDOWN,REASON_RULE)==0 then return end
	local tok=Duel.CreateToken(p,tokCode)
	if tok and Duel.MoveToField(tok,tp,p,LOCATION_SZONE,POS_FACEUP,true) then
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_CHANGE_TYPE)
		e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		e1:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_MSCHANGE-RESET_TURN_SET)
		tok:RegisterEffect(e1)
		Era.SetStoredCharacter(tok,c,origin,owner)
		if wasSeedbed then Era.MarkSeedbed(tok) end
	end
end
function s.fuscon(e,tp,eg,ep,ev,re,r,rp)
	local ph=Duel.GetCurrentPhase()
	return Duel.GetTurnPlayer()~=tp and (ph==PHASE_MAIN1 or ph==PHASE_MAIN2)
end
function s.mfilter(tc,e)
	return tc:IsCanBeFusionMaterial() and not tc:IsImmuneToEffect(e)
end
function s.sfilter(tc,e)
	return tc:IsFaceup() and tc:IsAbleToGrave() and not tc:IsImmuneToEffect(e)
end
function s.fusgroup(tp,e)
	local g=Duel.GetMatchingGroup(s.mfilter,tp,LOCATION_MZONE,0,nil,e)
	local sg=Duel.GetMatchingGroup(s.sfilter,tp,0,LOCATION_SZONE,nil,e)
	g:Merge(sg)
	return g
end
function s.fusfilter(fc,e,tp,mg)
	return fc:IsType(TYPE_FUSION) and fc:IsSetCard(SET_ERA_PAINTING)
		and fc:IsCanBeSpecialSummoned(e,SUMMON_TYPE_FUSION,tp,false,false)
		and fc:CheckFusionMaterial(mg,nil,tp)
end
function s.fustg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		local mg=s.fusgroup(tp,e)
		return Duel.IsExistingMatchingCard(s.fusfilter,tp,LOCATION_EXTRA,0,1,nil,e,tp,mg)
	end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA)
end
function s.fusop(e,tp,eg,ep,ev,re,r,rp)
	local mg=s.fusgroup(tp,e)
	local fg=Duel.GetMatchingGroup(s.fusfilter,tp,LOCATION_EXTRA,0,nil,e,tp,mg)
	if #fg==0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local fc=fg:Select(tp,1,1,nil):GetFirst()
	if not fc then return end
	local mat=Duel.SelectFusionMaterial(tp,fc,mg,nil,tp)
	if not mat or #mat==0 then return end
	fc:SetMaterial(mat)
	Duel.SendtoGrave(mat,REASON_EFFECT+REASON_MATERIAL+REASON_FUSION)
	Duel.BreakEffect()
	if Duel.SpecialSummon(fc,SUMMON_TYPE_FUSION,tp,tp,false,false,POS_FACEUP)>0 then
		fc:CompleteProcedure()
	end
end
