-- Sealed Toy Trainer
local s,id=c39609,39609
function s.initial_effect(c)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_IGNITION)
	e:SetRange(LOCATION_MZONE)
	e:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_SEARCH+CATEGORY_TOHAND)
	e:SetCountLimit(1)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
			and Duel.IsExistingMatchingCard(s.canAnimate,tp,LOCATION_SZONE,0,1,nil,tp) end
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_SZONE)
	end)
	e:SetOperation(s.animate)
	c:RegisterEffect(e)
	local guard=Effect.CreateEffect(c)
	guard:SetType(EFFECT_TYPE_FIELD)
	guard:SetRange(LOCATION_MZONE)
	guard:SetTargetRange(LOCATION_MZONE,0)
	guard:SetCode(EFFECT_CANNOT_BE_BATTLE_TARGET)
	guard:SetTarget(function(_,tc) return Era.Toys.isToy(tc) end)
	guard:SetValue(aux.imval1)
	c:RegisterEffect(guard)
	local boost=Effect.CreateEffect(c)
	boost:SetType(EFFECT_TYPE_SINGLE)
	boost:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	boost:SetRange(LOCATION_MZONE)
	boost:SetCode(EFFECT_UPDATE_ATTACK)
	boost:SetValue(function(e) return Era.Toys.count(e:GetHandlerPlayer())*600 end)
	c:RegisterEffect(boost)
	local def=boost:Clone()
	def:SetCode(EFFECT_UPDATE_DEFENSE)
	c:RegisterEffect(def)
end
function s.canAnimate(c,tp)
	return c:IsFaceup() and Era.Toys.isToy(c) and
		Duel.IsPlayerCanSpecialSummonMonster(tp,c:GetOriginalCode(),SET_SEALED_TOYS,TYPE_MONSTER+TYPE_EFFECT,0,0,1,RACE_MACHINE,ATTRIBUTE_DARK)
end
function s.animate(e,tp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local tc=Duel.SelectMatchingCard(tp,s.canAnimate,tp,LOCATION_SZONE,0,1,1,nil,tp):GetFirst()
	if not tc or tc:IsImmuneToEffect(e) then return end
	tc:AddMonsterAttribute(TYPE_EFFECT,ATTRIBUTE_DARK,RACE_MACHINE,1,0,0)
	if Duel.SpecialSummon(tc,0,tp,tp,true,false,POS_FACEUP)>0 and
		Duel.IsExistingMatchingCard(Era.Toys.searchable,tp,LOCATION_DECK,0,1,nil,id) and Duel.SelectYesNo(tp,aux.Stringid(id,0)) then
		Duel.BreakEffect()
		Era.Toys.search(tp,id,LOCATION_DECK)
	end
end
