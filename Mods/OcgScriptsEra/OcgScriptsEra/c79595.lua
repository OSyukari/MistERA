--79595 スタチューチュー・ルインズ (Sucking Statue Ruins)
local s,id=GetID()
local SET_SUCKING_STATUE=SET_SUCKING_STATUE or 0xe79
local COUNTER_MALIGNANT=COUNTER_MALIGNANT or 0x1e0b

function s.initial_effect(c)
	--① Activate (HOPT): optionally add 1 Sucking Statue monster from Deck to hand
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id,EFFECT_COUNT_CODE_OATH)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	--②a 1+ Malignant Counter: opponent's monster cannot activate effects
	local e2a=Effect.CreateEffect(c)
	e2a:SetType(EFFECT_TYPE_FIELD)
	e2a:SetCode(EFFECT_CANNOT_TRIGGER)
	e2a:SetRange(LOCATION_FZONE)
	e2a:SetTargetRange(0,LOCATION_MZONE)
	e2a:SetTarget(function(_,tc) return tc:IsFaceup() and tc:GetCounter(COUNTER_MALIGNANT)>=1 end)
	c:RegisterEffect(e2a)
	--②b 2+ Malignant Counter (opponent's turn): cannot be Fusion/Synchro/Xyz/Link material & cannot change battle position
	for _,code in ipairs({
		EFFECT_CANNOT_BE_FUSION_MATERIAL,
		EFFECT_CANNOT_BE_SYNCHRO_MATERIAL,
		EFFECT_CANNOT_BE_XYZ_MATERIAL,
		EFFECT_CANNOT_BE_LINK_MATERIAL,
		EFFECT_CANNOT_CHANGE_POSITION
	}) do
		local e2b=Effect.CreateEffect(c)
		e2b:SetType(EFFECT_TYPE_FIELD)
		e2b:SetCode(code)
		e2b:SetRange(LOCATION_FZONE)
		e2b:SetTargetRange(0,LOCATION_MZONE)
		e2b:SetCondition(function(e) return Duel.GetTurnPlayer()==1-e:GetHandlerPlayer() end)
		e2b:SetTarget(function(_,tc) return tc:IsFaceup() and tc:GetCounter(COUNTER_MALIGNANT)>=2 end)
		e2b:SetValue(1)
		c:RegisterEffect(e2b)
	end
	--②c 3+ Malignant Counter: ATK/DEF become 0
	local e2c=Effect.CreateEffect(c)
	e2c:SetType(EFFECT_TYPE_FIELD)
	e2c:SetCode(EFFECT_SET_ATTACK_FINAL)
	e2c:SetRange(LOCATION_FZONE)
	e2c:SetTargetRange(0,LOCATION_MZONE)
	e2c:SetTarget(function(_,tc) return tc:IsFaceup() and tc:GetCounter(COUNTER_MALIGNANT)>=3 end)
	e2c:SetValue(0)
	c:RegisterEffect(e2c)
	local e2d=e2c:Clone()
	e2d:SetCode(EFFECT_SET_DEFENSE_FINAL)
	c:RegisterEffect(e2d)
	--③ While you control an EARTH Elemental Fusion Monster, opponent cannot target this card
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_SINGLE)
	e3:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e3:SetRange(LOCATION_FZONE)
	e3:SetCode(EFFECT_CANNOT_BE_EFFECT_TARGET)
	e3:SetCondition(s.protcon)
	e3:SetValue(aux.tgoval)
	c:RegisterEffect(e3)
end

function s.thfilter(c)
	return c:IsSetCard(SET_SUCKING_STATUE) and c:IsType(TYPE_MONSTER) and c:IsAbleToHand()
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local g=Duel.GetMatchingGroup(s.thfilter,tp,LOCATION_DECK,0,nil)
	if #g>0 and Duel.SelectYesNo(tp,aux.Stringid(id,0)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local sg=g:Select(tp,1,1,nil)
		Duel.SendtoHand(sg,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,sg)
	end
end

function s.protfilter(c)
	return c:IsFaceup() and c:IsType(TYPE_FUSION) and c:IsAttribute(ATTRIBUTE_EARTH) and c:IsRace(RACE_ELEMENTAL)
end
function s.protcon(e)
	return Duel.IsExistingMatchingCard(s.protfilter,e:GetHandlerPlayer(),LOCATION_MZONE,0,1,nil)
end
