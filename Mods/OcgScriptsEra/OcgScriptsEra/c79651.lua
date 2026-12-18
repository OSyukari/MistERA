--ゴブリンの巣穴 (Goblin's Den)
function c79651.initial_effect(c)
	--Activate Field Spell
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_ACTIVATE)
	e0:SetCode(EVENT_FREE_CHAIN)
	c:RegisterEffect(e0)
	--① Your Main Phase (HOPT): add 1 Goblin card from GY to hand
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_TOHAND)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_FZONE)
	e1:SetCountLimit(1,79651)
	e1:SetTarget(c79651.thtg)
	e1:SetOperation(c79651.thop)
	c:RegisterEffect(e1)
	--② Continuous: your Goblin monsters can attack directly
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD)
	e2:SetCode(EFFECT_DIRECT_ATTACK)
	e2:SetRange(LOCATION_FZONE)
	e2:SetTargetRange(LOCATION_MZONE,0)
	e2:SetTarget(c79651.datg)
	c:RegisterEffect(e2)
	--Event: direct battle damage by your Male Goblin -> notify opponent duelist event
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e3:SetCode(EVENT_BATTLE_DAMAGE)
	e3:SetRange(LOCATION_FZONE)
	e3:SetCondition(c79651.evcon)
	e3:SetOperation(c79651.evop)
	c:RegisterEffect(e3)
end
function c79651.thfilter(c)
	return Era.IsGoblin(c) and c:IsAbleToHand()
end
function c79651.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c79651.thfilter,tp,LOCATION_GRAVE,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_GRAVE)
end
function c79651.thop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c79651.thfilter),tp,LOCATION_GRAVE,0,1,1,nil)
	if #g>0 then
		Duel.SendtoHand(g,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,g)
	end
end
function c79651.datg(e,c)
	return Era.IsGoblin(c)
end
function c79651.evcon(e,tp,eg,ep,ev,re,r,rp)
	local a=Duel.GetAttacker()
	return ep==1-tp and Duel.GetAttackTarget()==nil and a and a:IsControler(tp) and Era.IsGoblin(a) and Era.IsMale(a)
end
function c79651.evop(e,tp,eg,ep,ev,re,r,rp)
	Era.Trigger(e:GetHandler(),"den",nil,ev,Duel.GetAttacker())
end
