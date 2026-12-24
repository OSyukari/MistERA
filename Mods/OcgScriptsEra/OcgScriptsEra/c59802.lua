--59802 トリップアロマリリス－スイート・マジョラム (Trip Aromalilith Sweet Marjoram)
local s,id=GetID()
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddSynchroProcedure(c,aux.FilterBoolFunction(Card.IsRace,RACE_PLANT),aux.NonTuner(nil),1)
	--① Ignition (HOPT): if your LP >= opp LP + 10000, heal opp to match your LP, add 1 Spell from Deck, +1 player Aphrodisiac Counter on opp
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_RECOVER+CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCountLimit(1,id)
	e1:SetCondition(s.thcon)
	e1:SetTarget(s.thtg)
	e1:SetOperation(s.thop)
	c:RegisterEffect(e1)
	--② Mandatory: during your turn, when your Aroma monster inflicts battle damage to opp, gain that much LP
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_RECOVER)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e2:SetCode(EVENT_BATTLE_DAMAGE)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCondition(s.reccon)
	e2:SetOperation(s.recop)
	c:RegisterEffect(e2)
	--③ Continuous: your Aroma monsters gain 100 ATK per opp player Aphrodisiac Counter & piercing
	local e3a=Effect.CreateEffect(c)
	e3a:SetType(EFFECT_TYPE_FIELD)
	e3a:SetCode(EFFECT_UPDATE_ATTACK)
	e3a:SetRange(LOCATION_MZONE)
	e3a:SetTargetRange(LOCATION_MZONE,0)
	e3a:SetTarget(aux.TargetBoolFunction(Card.IsSetCard,SET_AROMA))
	e3a:SetValue(s.atkval)
	c:RegisterEffect(e3a)
	local e3b=Effect.CreateEffect(c)
	e3b:SetType(EFFECT_TYPE_FIELD)
	e3b:SetCode(EFFECT_PIERCE)
	e3b:SetRange(LOCATION_MZONE)
	e3b:SetTargetRange(LOCATION_MZONE,0)
	e3b:SetTarget(aux.TargetBoolFunction(Card.IsSetCard,SET_AROMA))
	c:RegisterEffect(e3b)
	--Attack binding narration
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	e4:SetCode(EVENT_ATTACK_ANNOUNCE)
	e4:SetOperation(s.atkop)
	c:RegisterEffect(e4)
end

local function getPlayerAphro(p)
	return Duel.GetFlagEffect(p,COUNTER_APHRODISIAC)>0 and Duel.GetFlagEffectLabel(p,COUNTER_APHRODISIAC) or 0
end
local function addPlayerAphro(p,delta)
	local cur=getPlayerAphro(p)+(delta or 1)
	if cur<0 then cur=0 end
	if Duel.GetFlagEffect(p,COUNTER_APHRODISIAC)==0 then
		Duel.RegisterFlagEffect(p,COUNTER_APHRODISIAC,0,0,1,cur)
	else
		Duel.SetFlagEffectLabel(p,COUNTER_APHRODISIAC,cur)
	end
	return cur
end

function s.thcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetLP(tp)>=Duel.GetLP(1-tp)+10000
end
function s.thfilter(c)
	return c:IsType(TYPE_SPELL) and c:IsAbleToHand()
end
function s.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
end
function s.thop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local diff=Duel.GetLP(tp)-Duel.GetLP(1-tp)
	if diff>0 then
		Duel.Recover(1-tp,diff,REASON_EFFECT)
	end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,s.thfilter,tp,LOCATION_DECK,0,1,1,nil)
	if #g>0 and Duel.SendtoHand(g,nil,REASON_EFFECT)>0 then
		Duel.ConfirmCards(1-tp,g)
	end
	local ct=addPlayerAphro(1-tp,1)
	Era.Trigger(c,"arouse",nil,ct,c,tp)
end

function s.reccon(e,tp,eg,ep,ev,re,r,rp)
	local rc=eg:GetFirst()
	return Duel.GetTurnPlayer()==tp and ep==1-tp and rc and rc:IsControler(tp) and rc:IsSetCard(SET_AROMA)
end
function s.recop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:IsFaceup() then return end
	Era.Trigger(c,"drain",nil,1,c,tp)
	Duel.Recover(tp,ev,REASON_EFFECT)
end

function s.atkval(e,c)
	return getPlayerAphro(1-e:GetHandlerPlayer())*100
end

function s.atkop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local bc=Duel.GetAttackTarget()
	if bc then
		Era.Trigger(c,"attack_monster",bc,1,c,tp)
	else
		Era.Trigger(c,"attack_direct",nil,1,c,tp)
	end
end
