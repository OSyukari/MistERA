-- System: Abi-Eshuh Toki
local s,id=c16003,16003
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddLinkProcedure(c,nil,2,4,function(g) return g:IsExists(s.toki,1,nil) end)
	local target=Effect.CreateEffect(c)
	target:SetType(EFFECT_TYPE_SINGLE)
	target:SetCode(EFFECT_CANNOT_BE_EFFECT_TARGET)
	target:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	target:SetRange(LOCATION_MZONE+LOCATION_SZONE)
	target:SetValue(1)
	c:RegisterEffect(target)
	local protect=Effect.CreateEffect(c)
	protect:SetType(EFFECT_TYPE_FIELD)
	protect:SetCode(EFFECT_INDESTRUCTABLE)
	protect:SetRange(LOCATION_MZONE+LOCATION_SZONE)
	protect:SetTargetRange(LOCATION_SZONE,0)
	protect:SetTarget(function(e,tc) return tc:GetSequence()<5 and (tc:GetOriginalType()&TYPE_MONSTER)~=0 end)
	protect:SetValue(1)
	c:RegisterEffect(protect)
	local atk=Effect.CreateEffect(c)
	atk:SetType(EFFECT_TYPE_SINGLE)
	atk:SetCode(EFFECT_UPDATE_ATTACK)
	atk:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	atk:SetRange(LOCATION_MZONE)
	atk:SetValue(function(e,c)
		return 400*Duel.GetMatchingGroupCount(Era.MillenniumMonster,c:GetControler(),LOCATION_ONFIELD,0,c)
	end)
	c:RegisterEffect(atk)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_QUICK_O)
	e:SetDescription(aux.Stringid(id,2))
	e:SetRange(LOCATION_MZONE+LOCATION_SZONE)
	e:SetCode(EVENT_FREE_CHAIN)
	e:SetCountLimit(1,id)
	e:SetTarget(s.target)
	e:SetOperation(s.toggle)
	c:RegisterEffect(e)
end
function s.toki(c)
	return c:IsCode(6003) and c:IsSummonType(SUMMON_TYPE_SPECIAL) and c:IsSummonLocation(LOCATION_SZONE)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if c:IsLocation(LOCATION_SZONE) then return Era.MillenniumSelfTarget(e,tp,eg,ep,ev,re,r,rp,chk) end
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0 and c:IsCanBePlacedOnField(tp) end
end
function s.toggle(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	if c:IsLocation(LOCATION_MZONE) then Era.MillenniumPlace(e,tp,c)
	elseif Era.MillenniumSelfSummon(e,tp) then
		local effect=Effect.CreateEffect(c)
		effect:SetType(EFFECT_TYPE_SINGLE)
		effect:SetCode(EFFECT_PIERCE)
		effect:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
		c:RegisterEffect(effect)
	end
end
