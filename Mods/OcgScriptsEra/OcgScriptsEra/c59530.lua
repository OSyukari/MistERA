--E.R.A.ShadDOLL.Midrash
function c59530.initial_effect(c)
	Duel.EnableGlobalFlag(GLOBALFLAG_SPSUMMON_COUNT)
	--fusion material
	c:EnableReviveLimit()
	aux.AddFusionProcFun2(c,aux.FilterBoolFunction(Card.IsFusionSetCard,SET_SHADDOLL),c59530.matfilter2,true)
	--①a cannot be destroyed by card effects
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e1:SetCode(EFFECT_INDESTRUCTABLE_EFFECT)
	e1:SetRange(LOCATION_MZONE)
	e1:SetValue(1)
	c:RegisterEffect(e1)
	--①b opponent can only Special Summon once per turn while opponent is a female duelist
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD)
	e2:SetCode(EFFECT_SPSUMMON_COUNT_LIMIT)
	e2:SetRange(LOCATION_MZONE)
	e2:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e2:SetTargetRange(0,1)
	e2:SetCondition(c59530.limcon)
	e2:SetValue(1)
	c:RegisterEffect(e2)
	--②a on attack declaration: target 1 opponent's card; return it to hand
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(59530,0))
	e3:SetCategory(CATEGORY_TOHAND)
	e3:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e3:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e3:SetCode(EVENT_ATTACK_ANNOUNCE)
	e3:SetTarget(c59530.thtg)
	e3:SetOperation(c59530.thop)
	c:RegisterEffect(e3)
	--②b battle damage to female opponent duelist: wind-torment event
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_F)
	e4:SetCode(EVENT_BATTLE_DAMAGE)
	e4:SetCondition(c59530.dmgcon)
	e4:SetOperation(c59530.dmgop)
	c:RegisterEffect(e4)
	--③ your Main/Battle Phase (HOPT): banish from field or GY; mind-alter female opponent duelist
	local e5=Effect.CreateEffect(c)
	e5:SetDescription(aux.Stringid(59530,1))
	e5:SetType(EFFECT_TYPE_QUICK_O)
	e5:SetCode(EVENT_FREE_CHAIN)
	e5:SetRange(LOCATION_MZONE+LOCATION_GRAVE)
	e5:SetCountLimit(1,59530)
	e5:SetHintTiming(0,TIMING_MAIN_END+TIMING_BATTLE_START+TIMING_BATTLE_END)
	e5:SetCondition(c59530.rstcon)
	e5:SetCost(aux.bfgcost)
	e5:SetOperation(c59530.rstop)
	c:RegisterEffect(e5)
end
function c59530.matfilter2(c)
	return c:IsFusionSetCard(SET_SHADDOLL_ERA) or c:IsFusionCode(179530)
end
function c59530.limcon(e)
	return Era.IsFemaleOpponentDuelist(e:GetHandlerPlayer())
end
function c59530.thtg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsOnField() and chkc:IsControler(1-tp) and chkc:IsAbleToHand() end
	if chk==0 then return Duel.IsExistingTarget(Card.IsAbleToHand,tp,0,LOCATION_ONFIELD,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RTOHAND)
	local g=Duel.SelectTarget(tp,Card.IsAbleToHand,tp,0,LOCATION_ONFIELD,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,g,1,0,0)
end
function c59530.thop(e,tp,eg,ep,ev,re,r,rp)
	local tc=Duel.GetFirstTarget()
	if tc and tc:IsRelateToEffect(e) then
		Duel.SendtoHand(tc,nil,REASON_EFFECT)
	end
end
function c59530.dmgcon(e,tp,eg,ep,ev,re,r,rp)
	return ep~=tp and ev>0 and Era.IsFemaleOpponentDuelist(tp)
end
function c59530.dmgop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Era.Trigger(c,"doll",nil,ev,c)
end
function c59530.rstcon(e,tp,eg,ep,ev,re,r,rp)
	local ph=Duel.GetCurrentPhase()
	return Duel.GetCurrentChain()==0 and Duel.GetTurnPlayer()==tp
		and (ph==PHASE_MAIN1 or ph==PHASE_MAIN2 or (ph>=PHASE_BATTLE_START and ph<=PHASE_BATTLE))
		and Era.IsFemaleOpponentDuelist(tp)
end
function c59530.rstop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Era.Trigger(c,"reset",nil,0,c)
end
