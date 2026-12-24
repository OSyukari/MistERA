--蜜穴のひきつけ / Lure of the Honey Hole
local s,id=GetID()
local SET_WAKURANMA=SET_WAKURANMA or 0xe7b
function s.initial_effect(c)
	--① Choose 1 own Wakuranma & 1 opponent monster: reduce ATK by DEF & stamp mark
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_ATKCHANGE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_END_PHASE)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	--② GY Quick: banish self; if chosen opponent monster has mark, chosen own Wakuranma battle indest this turn
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_BATTLE_START)
	e2:SetCost(aux.bfgcost)
	e2:SetTarget(s.target)
	e2:SetOperation(s.gyop)
	c:RegisterEffect(e2)
end
function s.wakfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_WAKURANMA)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.wakfilter,tp,LOCATION_MZONE,0,1,nil)
		and Duel.IsExistingMatchingCard(Card.IsFaceup,tp,0,LOCATION_MZONE,1,nil) end
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	local wc=Duel.SelectMatchingCard(tp,s.wakfilter,tp,LOCATION_MZONE,0,1,1,nil):GetFirst()
	if not wc then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	local oc=Duel.SelectMatchingCard(tp,Card.IsFaceup,tp,0,LOCATION_MZONE,1,1,nil):GetFirst()
	if not oc then return end
	local def=wc:IsDefenseAbove(0) and wc:GetDefense() or 0
	if def>0 then
		local e1=Effect.CreateEffect(e:GetHandler())
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_UPDATE_ATTACK)
		e1:SetValue(-def)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD)
		oc:RegisterEffect(e1)
	end
	Era.Wakuranma.AddFromCard(oc,wc)
	if oc:GetCode()~=wc:GetCode() then
		if Era.Gender(oc)==ERA_GENDER_FEMALE then
			Era.Trigger(e:GetHandler(),"lure_f",oc,0,wc,tp)
		elseif Era.HasPenis(oc) then
			Era.Trigger(e:GetHandler(),"lure_m",oc,0,wc,tp)
		end
	end
end
function s.gyop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	local oc=Duel.SelectMatchingCard(tp,Card.IsFaceup,tp,0,LOCATION_MZONE,1,1,nil):GetFirst()
	if not oc then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	local wc=Duel.SelectMatchingCard(tp,s.wakfilter,tp,LOCATION_MZONE,0,1,1,nil):GetFirst()
	if not wc then return end
	if Era.Wakuranma.HasAny(oc) then
		local e1=Effect.CreateEffect(e:GetHandler())
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_INDESTRUCTIBLE_BATTLE)
		e1:SetValue(1)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
		wc:RegisterEffect(e1)
		if oc:GetCode()~=wc:GetCode() then
			if Era.Gender(oc)==ERA_GENDER_FEMALE then
				Era.Trigger(e:GetHandler(),"wall_f",oc,0,wc,tp)
			elseif Era.HasPenis(oc) then
				Era.Trigger(e:GetHandler(),"wall_m",oc,0,wc,tp)
			end
		end
	end
end
