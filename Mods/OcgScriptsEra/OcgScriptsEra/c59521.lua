-- Slave Prediction Princess Coinorma (59521)
-- JP 59521_隷占術姫コインノーマ.ERB
local s,id=GetID()
local SET_PP=SET_PREDICTIONPRINCESS or 0xcc
local SET_SPP=SET_SLAVE_PREDICTION_PRINCESS or 0xe76
local BIBLIO=59526

function s.initial_effect(c)
	aux.EnablePendulumAttribute(c)
	-- P① Up to 3 times per turn: if you control another face-up Slave Prediction Princess Monster Card, flip 1 monster or expose opponent (if face-up Bibliomuse on field)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_POSITION)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_SZONE)
	e1:SetCountLimit(3,id)
	e1:SetCondition(s.pcon)
	e1:SetTarget(s.ptg)
	e1:SetOperation(s.pop)
	c:RegisterEffect(e1)
	-- M①a Entire tribute for DARK Ritual Monster
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_SINGLE)
	e2:SetCode(EFFECT_RITUAL_LEVEL)
	e2:SetValue(s.rlevel)
	c:RegisterEffect(e2)
	-- M①b Level becomes 9 while you control another face-up Prediction Princess Monster Card
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_SINGLE)
	e3:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e3:SetCode(EFFECT_CHANGE_LEVEL)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCondition(s.lvcon)
	e3:SetValue(9)
	c:RegisterEffect(e3)
	-- M② On Normal/Special Summon or Tributed for Ritual Summon: toss 3 coins; bounce up to Tails S/Ts, expose opponent Heads times
	local e4=Effect.CreateEffect(c)
	e4:SetDescription(aux.Stringid(id,2))
	e4:SetCategory(CATEGORY_COIN+CATEGORY_TOHAND)
	e4:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e4:SetProperty(EFFECT_FLAG_DELAY)
	e4:SetCode(EVENT_SUMMON_SUCCESS)
	e4:SetCountLimit(1,id+100)
	e4:SetTarget(s.cointg)
	e4:SetOperation(s.coinop)
	c:RegisterEffect(e4)
	local e5=e4:Clone()
	e5:SetCode(EVENT_SPSUMMON_SUCCESS)
	c:RegisterEffect(e5)
	local e6=e4:Clone()
	e6:SetCode(EVENT_RELEASE)
	e6:SetCondition(s.relcon)
	c:RegisterEffect(e6)
end

function s.otherSppFilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_SPP) and c:IsOriginalType(TYPE_MONSTER) and not c:IsCode(id)
end
function s.otherPpFilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_PP) and c:IsOriginalType(TYPE_MONSTER)
end
function s.bibliofilter(c)
	return c:IsFaceup() and c:IsCode(BIBLIO)
end
function s.posfilter(c)
	return c:IsFacedown() or c:IsCanTurnSet()
end

function s.pcon(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	return c:IsFaceup() and Duel.IsExistingMatchingCard(s.otherSppFilter,tp,LOCATION_ONFIELD,0,1,c)
end
function s.ptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		return Duel.IsExistingMatchingCard(s.posfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil)
			or Duel.IsExistingMatchingCard(s.bibliofilter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil)
	end
end
function s.pop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local hasMonster=Duel.IsExistingMatchingCard(s.posfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil)
	local hasBiblio=Duel.IsExistingMatchingCard(s.bibliofilter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil)
	if hasBiblio and (not hasMonster or Duel.SelectYesNo(tp,aux.Stringid(id,1))) then
		Era.Trigger(c,"p_expose",nil,0,nil,tp)
		return
	end
	if not hasMonster then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_POSCHANGE)
	local g=Duel.SelectMatchingCard(tp,s.posfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil)
	local tc=g:GetFirst()
	if not tc then return end
	if tc:IsFacedown() then
		Duel.ChangePosition(tc,POS_FACEUP_DEFENSE)
	else
		Duel.ChangePosition(tc,POS_FACEDOWN_DEFENSE)
	end
end

function s.rlevel(e,c)
	local lv=aux.GetCappedLevel(e:GetHandler())
	if c:IsAttribute(ATTRIBUTE_DARK) then
		local clv=c:GetLevel()
		return (lv<<16)+clv
	else return lv end
end
function s.lvcon(e)
	local c=e:GetHandler()
	return Duel.IsExistingMatchingCard(s.otherPpFilter,c:GetControler(),LOCATION_ONFIELD,0,1,c)
end

function s.relcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsReason(REASON_RITUAL)
end
function s.cointg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_COIN,nil,0,tp,3)
end
function s.coinop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local r1,r2,r3=Duel.TossCoin(tp,3)
	local heads=r1+r2+r3
	local tails=3-heads
	if tails>0 and Duel.IsExistingMatchingCard(Card.IsAbleToHand,tp,0,LOCATION_SZONE,1,nil)
		and Duel.SelectYesNo(tp,aux.Stringid(id,3)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RTOHAND)
		local g=Duel.SelectMatchingCard(tp,Card.IsAbleToHand,tp,0,LOCATION_SZONE,1,tails,nil)
		if #g>0 then
			Duel.SendtoHand(g,nil,REASON_EFFECT)
		end
	end
	if heads>0 then
		local hasBiblio=Duel.IsExistingMatchingCard(s.bibliofilter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil)
		Era.Trigger(c,hasBiblio and "coin_expose_biblio" or "coin_expose",nil,heads,nil,tp)
	end
end
