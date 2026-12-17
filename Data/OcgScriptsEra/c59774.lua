--サラスヴァティー・ドラグマーラ (Sarasvati Dogmarra)
function c59774.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddFusionProcCodeFun(c,39773,c59774.matfilter,2,true,true)
	--① Opponent's Male monsters lose 300 ATK/DEF per female monster in either GY
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetCode(EFFECT_UPDATE_ATTACK)
	e1:SetRange(LOCATION_MZONE)
	e1:SetTargetRange(0,LOCATION_MZONE)
	e1:SetTarget(function(e,tc) return Era.MaleFilter(tc) end)
	e1:SetValue(c59774.atkval)
	c:RegisterEffect(e1)
	local e1b=e1:Clone()
	e1b:SetCode(EFFECT_UPDATE_DEFENSE)
	c:RegisterEffect(e1b)
	--② Negate the effects of face-up Male monsters on the field with 1500 or less ATK
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD)
	e2:SetCode(EFFECT_DISABLE)
	e2:SetRange(LOCATION_MZONE)
	e2:SetTargetRange(LOCATION_MZONE,LOCATION_MZONE)
	e2:SetTarget(c59774.distg)
	c:RegisterEffect(e2)
	--③ Sent from field to GY (HOPT): return this to Extra Deck, then Ritual Summon 1 "Dogmarra" Ritual Monster from hand/GY
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_TOEXTRA+CATEGORY_SPECIAL_SUMMON)
	e3:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e3:SetProperty(EFFECT_FLAG_DELAY)
	e3:SetCode(EVENT_TO_GRAVE)
	e3:SetCountLimit(1,59774+200)
	e3:SetCondition(c59774.spcon)
	e3:SetTarget(c59774.sptg)
	e3:SetOperation(c59774.spop)
	c:RegisterEffect(e3)
	--End Phase narration event (EraDuel_59774_endPhase)
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e4:SetCode(EVENT_PHASE+PHASE_END)
	e4:SetRange(LOCATION_MZONE)
	e4:SetCountLimit(1)
	e4:SetOperation(c59774.epop)
	c:RegisterEffect(e4)
end
function c59774.matfilter(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c)
end
function c59774.gyfemfilter(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c)
end
function c59774.atkval(e,c)
	return Duel.GetMatchingGroupCount(c59774.gyfemfilter,0,LOCATION_GRAVE,LOCATION_GRAVE,nil)*-300
end
function c59774.distg(e,c)
	return Era.MaleFilter(c) and c:IsAttackBelow(1500)
end
function c59774.spcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsPreviousLocation(LOCATION_ONFIELD)
end
function c59774.ritfilter(c,e,tp)
	return c:IsSetCard(SET_DOGMARRA) and c:IsType(TYPE_RITUAL) and c:IsType(TYPE_MONSTER)
		and c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_RITUAL,tp,true,true)
end
function c59774.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsAbleToExtra() and Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(c59774.ritfilter,tp,LOCATION_HAND+LOCATION_GRAVE,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_TOEXTRA,c,1,0,0)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_HAND+LOCATION_GRAVE)
end
function c59774.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or Duel.SendtoDeck(c,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)==0 then return end
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c59774.ritfilter),tp,LOCATION_HAND+LOCATION_GRAVE,0,1,1,nil,e,tp)
	local tc=g:GetFirst()
	if tc and Duel.SpecialSummon(tc,SUMMON_TYPE_RITUAL,tp,tp,true,true,POS_FACEUP)>0 then
		tc:CompleteProcedure()
	end
end
function c59774.epop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local g=Duel.GetMatchingGroup(Era.MaleFilter,tp,0,LOCATION_MZONE,nil)
	if #g>0 then
		Era.Trigger(c,"endPhase",g:GetFirst(),0,c)
	end
end
