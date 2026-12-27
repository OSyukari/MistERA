--EcM Dark Magician Girl (59691)
local s,id=GetID()
function s.initial_effect(c)
	Era.EnablePendulumAttribute(c)
	Era.EcM.RegisterPendulumSummon(c,id)
	--P1: EcM Pendulum Monsters you control gain 300 ATK per distinct-name face-up EcM P-Monster in your Extra Deck
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetCode(EFFECT_UPDATE_ATTACK)
	e1:SetRange(LOCATION_SZONE)
	e1:SetTargetRange(LOCATION_MZONE,0)
	e1:SetCondition(function(e) return e:GetHandler():IsFaceup() end)
	e1:SetTarget(function(e,tc) return Era.EcM.IsPendulum(tc) end)
	e1:SetValue(s.atkval)
	c:RegisterEffect(e1)
	--M1: Send 1 other Female monster from Deck to Extra Deck face-up -> SS self from hand
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_HAND)
	e2:SetCountLimit(1,id)
	e2:SetCost(s.spcost)
	e2:SetTarget(s.sptg)
	e2:SetOperation(s.spop)
	c:RegisterEffect(e2)
	--M2: Added to Extra Deck face-up -> pay 1000 LP, search EcM Spell/Trap
	Era.EcM.RegisterExtraTrigger(c,id)
end
function s.exfilter(c)
	return c:IsFaceup() and Era.EcM.IsPendulum(c)
end
function s.atkval(e,c)
	local g=Duel.GetMatchingGroup(s.exfilter,e:GetHandlerPlayer(),LOCATION_EXTRA,0,nil)
	return g:GetClassCount(Card.GetCode)*300
end
function s.costfilter(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and not c:IsCode(id)
end
function s.spcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.costfilter,tp,LOCATION_DECK,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local g=Duel.SelectMatchingCard(tp,s.costfilter,tp,LOCATION_DECK,0,1,1,nil)
	if #g>0 then
		Era.EcM.SendToMyExtra(g:GetFirst(),tp,REASON_COST,false,e:GetHandler())
	end
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) then
		Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP)
	end
end
