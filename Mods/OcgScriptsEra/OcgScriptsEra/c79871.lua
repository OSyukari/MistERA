--79871 堕落傭兵の前哨地 (Corrupted Mercenary Outpost)
local s,id=GetID()
local SET_CM=SET_CORRUPTED_MERCENARY or 0xe6c
function s.initial_effect(c)
	--Activate
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_ACTIVATE)
	e0:SetCode(EVENT_FREE_CHAIN)
	c:RegisterEffect(e0)
	--① While a "Corrupted Mercenary" monster is on the field, cannot be destroyed by opponent's card effects
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e1:SetRange(LOCATION_FZONE)
	e1:SetCode(EFFECT_INDESTRUCTABLE_EFFECT)
	e1:SetCondition(s.indcon)
	e1:SetValue(aux.indoval)
	c:RegisterEffect(e1)
	--② End Phase effect doubling is checked directly by 39620-39624 while this card is face-up on the field
	--③ Extra Normal Summon for 1 "Corrupted Mercenary" monster during your Main Phase
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,0))
	e3:SetType(EFFECT_TYPE_FIELD)
	e3:SetCode(EFFECT_EXTRA_SUMMON_COUNT)
	e3:SetRange(LOCATION_FZONE)
	e3:SetTargetRange(LOCATION_HAND+LOCATION_MZONE,0)
	e3:SetTarget(aux.TargetBoolFunction(Card.IsSetCard,SET_CM))
	c:RegisterEffect(e3)
end

function s.indcon(e)
	return Duel.IsExistingMatchingCard(function(tc)
		return tc:IsFaceup() and tc:IsSetCard(SET_CM) and tc:IsType(TYPE_MONSTER)
	end,e:GetHandlerPlayer(),LOCATION_MZONE,LOCATION_MZONE,1,nil)
end
