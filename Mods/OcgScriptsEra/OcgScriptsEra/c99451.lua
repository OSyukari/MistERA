-- 99451 Lullaby of the Abyssal Womb (ララバイ・オブ・アビサル・ウーム / 胎獄の喘響)
local s,id=GetID()
local SET_WOMB_PRISON=SET_WOMB_PRISON or 0xe7e

function s.initial_effect(c)
	-- Activate
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_ACTIVATE)
	e0:SetCode(EVENT_FREE_CHAIN)
	c:RegisterEffect(e0)
	-- ① Your End Phase: if >=2 active Kantai monsters, draw 1 (mandatory, HOPT)
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_DRAW)
	e1:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e1:SetCode(EVENT_PHASE+PHASE_END)
	e1:SetRange(LOCATION_SZONE)
	e1:SetCountLimit(1,id)
	e1:SetCondition(s.drcon)
	e1:SetTarget(s.drtg)
	e1:SetOperation(s.drop)
	c:RegisterEffect(e1)
	-- ② Opponent monsters lose 400 ATK per non-WombPrison + 100 ATK per WombPrison Kantai monster
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD)
	e2:SetCode(EFFECT_UPDATE_ATTACK)
	e2:SetRange(LOCATION_SZONE)
	e2:SetTargetRange(0,LOCATION_MZONE)
	e2:SetValue(s.atkval)
	c:RegisterEffect(e2)
	-- ③ Your WombPrison monsters gain 300 DEF per non-WombPrison + 100 DEF per WombPrison Kantai monster
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_FIELD)
	e3:SetCode(EFFECT_UPDATE_DEFENSE)
	e3:SetRange(LOCATION_SZONE)
	e3:SetTargetRange(LOCATION_MZONE,0)
	e3:SetTarget(aux.TargetBoolFunction(Card.IsSetCard,SET_WOMB_PRISON))
	e3:SetValue(s.defval)
	c:RegisterEffect(e3)
end

function s.drcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetTurnPlayer()==tp and Era.WombPrison.ActiveMonsterCount(tp)>=2
end
function s.drtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_DRAW,nil,0,tp,1)
end
function s.drop(e,tp,eg,ep,ev,re,r,rp)
	if e:GetHandler():IsRelateToEffect(e) and Duel.IsPlayerCanDraw(tp,1) then
		Duel.Draw(tp,1,REASON_EFFECT)
	end
end

function s.atkval(e,c)
	local theme,nonTheme=Era.WombPrison.ActiveMonsterCounts(e:GetHandlerPlayer())
	return -(nonTheme*400+theme*100)
end

function s.defval(e,c)
	local theme,nonTheme=Era.WombPrison.ActiveMonsterCounts(e:GetHandlerPlayer())
	return nonTheme*300+theme*100
end
