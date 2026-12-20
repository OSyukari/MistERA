-- C&C Callsign 00 Neru
local s,id=c6004,6004
function s.initial_effect(c)
	local e=Effect.CreateEffect(c)
	e:SetDescription(aux.Stringid(id,0))
	e:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e:SetType(EFFECT_TYPE_QUICK_O)
	e:SetCode(EVENT_FREE_CHAIN)
	e:SetRange(LOCATION_HAND+LOCATION_GRAVE+LOCATION_SZONE)
	e:SetCountLimit(1,id)
	e:SetCondition(function(e,tp)
		return Duel.IsMainPhase() and Duel.GetMatchingGroupCount(s.regularSlot,tp,LOCATION_SZONE,0,nil)==5
	end)
	e:SetTarget(Era.MillenniumSelfTarget)
	e:SetOperation(Era.MillenniumSelfSummon)
	c:RegisterEffect(e)
	Era.MillenniumTrigger(c,id,s.boost,nil,CATEGORY_ATKCHANGE+CATEGORY_DISABLE,true,false,1)
	local d=Effect.CreateEffect(c)
	d:SetDescription(aux.Stringid(id,2))
	d:SetCategory(CATEGORY_DESTROY)
	d:SetType(EFFECT_TYPE_IGNITION)
	d:SetRange(LOCATION_MZONE)
	d:SetCountLimit(1,id+200000)
	d:SetTarget(s.target)
	d:SetOperation(s.destroy)
	c:RegisterEffect(d)
end
function s.regularSlot(c) return c:GetSequence()<5 end
function s.boost(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or c:IsFacedown() then return end
	local atk=Effect.CreateEffect(c)
	atk:SetType(EFFECT_TYPE_SINGLE)
	atk:SetCode(EFFECT_UPDATE_ATTACK)
	atk:SetValue(1000)
	atk:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
	c:RegisterEffect(atk)
	if not c:IsSummonLocation(LOCATION_SZONE) or not c:IsSummonType(SUMMON_TYPE_SPECIAL)
		or not Duel.IsExistingMatchingCard(Card.IsFaceup,tp,0,LOCATION_MZONE,1,nil)
		or not Duel.SelectYesNo(tp,aux.Stringid(id,1)) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	local tc=Duel.SelectMatchingCard(tp,Card.IsFaceup,tp,0,LOCATION_MZONE,1,1,nil):GetFirst()
	Duel.NegateRelatedChain(tc,RESET_TURN_SET)
	for _,code in ipairs({EFFECT_DISABLE,EFFECT_DISABLE_EFFECT}) do
		local neg=Effect.CreateEffect(c)
		neg:SetType(EFFECT_TYPE_SINGLE)
		neg:SetProperty(EFFECT_FLAG_IGNORE_IMMUNE)
		neg:SetCode(code)
		neg:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
		tc:RegisterEffect(neg,true)
	end
end
function s.count(tp)
	return Duel.GetMatchingGroupCount(Era.MillenniumMonster,tp,LOCATION_ONFIELD,0,nil,Era.SET_CC)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	local g=Duel.GetFieldGroup(tp,0,LOCATION_ONFIELD)
	if chk==0 then return #g>0 and s.count(tp)>0 end
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,g,1,0,0)
end
function s.destroy(e,tp)
	local n=s.count(tp)
	if n==0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
	local g=Duel.SelectMatchingCard(tp,nil,tp,0,LOCATION_ONFIELD,1,n,nil)
	if #g>0 then Duel.Destroy(g,REASON_EFFECT) end
end
