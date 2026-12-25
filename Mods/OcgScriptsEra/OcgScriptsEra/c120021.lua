-- Dark Magician Girl MAX Burst (120021)
-- JP 20021_ブラック・マジシャン・ガール・MAXバースト.ERB (@CARD_120021)
local s,id=GetID()

function s.initial_effect(c)
	-- ① While you control "Magician Girl's Rod" (120022), gain 300 ATK per Spellcaster in both GYs
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetCode(EFFECT_UPDATE_ATTACK)
	e1:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCondition(s.atkcon)
	e1:SetValue(s.atkval)
	c:RegisterEffect(e1)
	-- ② While you do not control "Magician Girl's Robe" (120023), cannot attack
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_SINGLE)
	e2:SetCode(EFFECT_CANNOT_ATTACK)
	e2:SetCondition(s.noatkcon)
	c:RegisterEffect(e2)
	-- End Phase reaction: while without Robe (120023), trigger exposure event on DMG (1000)
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e3:SetCode(EVENT_PHASE+PHASE_END)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1)
	e3:SetCondition(s.rxcon)
	e3:SetOperation(s.rxop)
	c:RegisterEffect(e3)
end

function s.atkcon(e)
	return Duel.IsExistingMatchingCard(function(tc) return tc:IsFaceup() and tc:IsCode(120022) end,e:GetHandlerPlayer(),LOCATION_MZONE,0,1,nil)
end

function s.atkval(e,c)
	return Duel.GetMatchingGroupCount(Card.IsRace,0,LOCATION_GRAVE,LOCATION_GRAVE,nil,RACE_SPELLCASTER)*300
end

function s.noatkcon(e)
	return not Duel.IsExistingMatchingCard(function(tc) return tc:IsFaceup() and tc:IsCode(120023) end,e:GetHandlerPlayer(),LOCATION_MZONE,0,1,nil)
end

function s.rxcon(e,tp)
	local c=e:GetHandler()
	return c:IsFaceup() and s.noatkcon(e)
end

function s.rxop(e,tp)
	Era.Trigger(e:GetHandler(),"endPhase_expose",e:GetHandler())
end
