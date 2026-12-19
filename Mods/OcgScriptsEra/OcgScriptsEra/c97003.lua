--性獄神の秘儀 (Secret Rite of the Sex-Patron)
local s,id,o=GetID()
function s.initial_effect(c)
	--① (HOPT): If Fusion + Synchro + Xyz Sex-Patron monsters exist in your field/GY: banish all cards opponent controls
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_REMOVE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_END_PHASE)
	e1:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e1:SetCondition(s.con)
	e1:SetTarget(s.tg)
	e1:SetOperation(s.op)
	c:RegisterEffect(e1)
end
function s.typefilter(c,t)
	return c:IsSetCard(SET_SEX_PATRON) and c:IsType(t) and (c:IsLocation(LOCATION_GRAVE) or c:IsFaceup())
end
function s.con(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(s.typefilter,tp,LOCATION_MZONE+LOCATION_GRAVE,0,1,nil,TYPE_FUSION)
		and Duel.IsExistingMatchingCard(s.typefilter,tp,LOCATION_MZONE+LOCATION_GRAVE,0,1,nil,TYPE_SYNCHRO)
		and Duel.IsExistingMatchingCard(s.typefilter,tp,LOCATION_MZONE+LOCATION_GRAVE,0,1,nil,TYPE_XYZ)
end
function s.tg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsAbleToRemove,tp,0,LOCATION_ONFIELD,1,nil) end
	local g=Duel.GetMatchingGroup(Card.IsAbleToRemove,tp,0,LOCATION_ONFIELD,nil)
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,g,#g,0,0)
end
function s.op(e,tp,eg,ep,ev,re,r,rp)
	local g=Duel.GetMatchingGroup(Card.IsAbleToRemove,tp,0,LOCATION_ONFIELD,nil)
	if #g>0 and Duel.Remove(g,POS_FACEUP,REASON_EFFECT)>0 then
		Era.Trigger(e:GetHandler(),"rite",g:GetFirst(),0,Era.SexPatronDuelistDoer(tp,e:GetHandler()))
	end
end
