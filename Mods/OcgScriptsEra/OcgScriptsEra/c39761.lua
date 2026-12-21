-- MIA Victim
local s,id=GetID()
function s.initial_effect(c)
	local recruit=Effect.CreateEffect(c)
	recruit:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_RELEASE)
	recruit:SetType(EFFECT_TYPE_IGNITION)
	recruit:SetRange(LOCATION_MZONE)
	recruit:SetCountLimit(1,id)
	recruit:SetTarget(s.recruittg)
	recruit:SetOperation(s.recruit)
	c:RegisterEffect(recruit)
	local rankup=Effect.CreateEffect(c)
	rankup:SetCategory(CATEGORY_SPECIAL_SUMMON)
	rankup:SetType(EFFECT_TYPE_IGNITION)
	rankup:SetRange(LOCATION_GRAVE)
	rankup:SetCountLimit(1,id+100000)
	rankup:SetCost(aux.bfgcost)
	rankup:SetTarget(s.ranktg)
	rankup:SetOperation(s.rankup)
	c:RegisterEffect(rankup)
	local heal=Effect.CreateEffect(c)
	heal:SetCategory(CATEGORY_RECOVER)
	heal:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	heal:SetRange(LOCATION_REMOVED)
	heal:SetCode(EVENT_PHASE+PHASE_END)
	heal:SetCountLimit(1)
	heal:SetCondition(function(e,tp) return Duel.GetTurnPlayer()==tp end)
	heal:SetOperation(function(e,tp) Duel.Recover(tp,200,REASON_EFFECT) end)
	c:RegisterEffect(heal)
end
function s.filter(c,e,tp)
	return c:IsSetCard(SET_MIA) and not c:IsCode(id) and c:IsLevelBelow(4)
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.recruittg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsReleasable() and Duel.GetMZoneCount(tp,c)>0
		and Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_DECK,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_RELEASE,c,1,tp,LOCATION_MZONE)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_DECK)
end
function s.recruit(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or Duel.Release(c,REASON_EFFECT)==0
		or Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,s.filter,tp,LOCATION_DECK,0,1,1,nil,e,tp)
	if #g>0 and Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP)>0 then
		Era.MIA.lockMachines(c,tp)
	end
end
function s.upgrade(c,e,tp,mc)
	return c:IsSetCard(SET_MIA) and c:IsType(TYPE_XYZ) and c:IsRank(mc:GetRank()+1)
		and mc:IsCanBeXyzMaterial(c) and Duel.GetLocationCountFromEx(tp,tp,mc,c)>0
		and c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_XYZ,tp,false,false)
end
function s.material(c,e,tp)
	return c:IsFaceup() and c:IsSetCard(SET_MIA) and c:IsType(TYPE_XYZ)
		and not c:IsImmuneToEffect(e)
		and Duel.IsExistingMatchingCard(s.upgrade,tp,LOCATION_EXTRA,0,1,nil,e,tp,c)
end
function s.ranktg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.material,tp,LOCATION_MZONE,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA)
end
function s.rankup(e,tp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_XMATERIAL)
	local mc=Duel.SelectMatchingCard(tp,s.material,tp,LOCATION_MZONE,0,1,1,nil,e,tp):GetFirst()
	if not mc then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local sc=Duel.SelectMatchingCard(tp,s.upgrade,tp,LOCATION_EXTRA,0,1,1,nil,e,tp,mc):GetFirst()
	if not sc then return end
	local mg=mc:GetOverlayGroup()
	if #mg>0 then Duel.Overlay(sc,mg) end
	sc:SetMaterial(Group.FromCards(mc))
	Duel.Overlay(sc,mc)
	if Duel.SpecialSummon(sc,SUMMON_TYPE_XYZ,tp,tp,false,false,POS_FACEUP)>0 then
		sc:CompleteProcedure()
		sc:RegisterFlagEffect(id,RESET_EVENT+RESETS_STANDARD,0,1)
	end
end
