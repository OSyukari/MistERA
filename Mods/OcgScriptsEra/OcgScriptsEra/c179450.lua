-- 179450 Guest of the Abyssal Womb (胎獄の客人)
local s,id=GetID()
local COUNTER_KANTAI=COUNTER_KANTAI or 0x1e0d

function s.initial_effect(c)
	c:EnableCounterPermit(COUNTER_KANTAI,LOCATION_SZONE)
	-- ①a Opponent cannot attack directly
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetCode(EFFECT_CANNOT_DIRECT_ATTACK)
	e1:SetRange(LOCATION_SZONE)
	e1:SetTargetRange(0,LOCATION_MZONE)
	e1:SetCondition(s.effcon)
	c:RegisterEffect(e1)
	-- ①b Battle damage you take is halved
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD)
	e2:SetCode(EFFECT_CHANGE_BATTLE_DAMAGE)
	e2:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e2:SetRange(LOCATION_SZONE)
	e2:SetTargetRange(1,0)
	e2:SetCondition(s.effcon)
	e2:SetValue(HALF_DAMAGE)
	c:RegisterEffect(e2)
	-- ② Opponent cannot target this card with card effects
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_SINGLE)
	e3:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e3:SetRange(LOCATION_SZONE)
	e3:SetCode(EFFECT_CANNOT_BE_EFFECT_TARGET)
	e3:SetCondition(s.effcon)
	e3:SetValue(aux.tgoval)
	c:RegisterEffect(e3)
end

function s.effcon(e)
	local c=e:GetHandler()
	return c:IsFaceup() and c:IsLocation(LOCATION_SZONE) and Era.WombPrison.IsPlayerEffective(c:GetControler(),c)
end
