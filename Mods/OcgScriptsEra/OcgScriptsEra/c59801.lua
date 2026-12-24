--59801 トリップアロマリリス－ローズマリー (Trip Aromalilith Rosemary)
local s,id=GetID()
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddSynchroProcedure(c,aux.FilterBoolFunction(Card.IsSetCard,SET_TRIP_AROMA),aux.NonTuner(nil),1)
	--① On Synchro Summon (HOPT): add 1 TripAroma S/T from Deck, then +1 player Aphrodisiac Counter on opponent
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetCountLimit(1,id)
	e1:SetCondition(function(e) return e:GetHandler():IsSummonType(SUMMON_TYPE_SYNCHRO) end)
	e1:SetTarget(s.thtg)
	e1:SetOperation(s.thop)
	c:RegisterEffect(e1)
	--② Mandatory: when opp Normal/Special Summons a monster(s), +1 Aphrodisiac Counter & arouse it
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_COUNTER)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e2:SetCode(EVENT_SUMMON_SUCCESS)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCondition(s.sumcon)
	e2:SetOperation(s.sumop)
	c:RegisterEffect(e2)
	local e2b=e2:Clone()
	e2b:SetCode(EVENT_SPSUMMON_SUCCESS)
	c:RegisterEffect(e2b)
	--③ Continuous: your Aroma monsters gain 200 ATK per opp monster with Aphrodisiac Counter & battle indestructible while opp has >=1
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
	e3b:SetCode(EFFECT_INDESTRUCTIBLE_BATTLE)
	e3b:SetRange(LOCATION_MZONE)
	e3b:SetTargetRange(LOCATION_MZONE,0)
	e3b:SetCondition(function(e) return s.oppcount(e:GetHandlerPlayer())>0 end)
	e3b:SetTarget(aux.TargetBoolFunction(Card.IsSetCard,SET_AROMA))
	e3b:SetValue(1)
	c:RegisterEffect(e3b)
	--Attack & post-attack binding narration
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	e4:SetCode(EVENT_ATTACK_ANNOUNCE)
	e4:SetOperation(s.atkop)
	c:RegisterEffect(e4)
	local e5=Effect.CreateEffect(c)
	e5:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	e5:SetCode(EVENT_BATTLED)
	e5:SetCondition(function(e) return Duel.GetAttacker()==e:GetHandler() end)
	e5:SetOperation(function(e,tp) Era.Trigger(e:GetHandler(),"attack_direct",nil,1,e:GetHandler(),tp) end)
	c:RegisterEffect(e5)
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

function s.thfilter(c)
	return c:IsSetCard(SET_TRIP_AROMA) and c:IsType(TYPE_SPELL+TYPE_TRAP) and c:IsAbleToHand()
end
function s.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
end
function s.thop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,s.thfilter,tp,LOCATION_DECK,0,1,1,nil)
	if #g>0 and Duel.SendtoHand(g,nil,REASON_EFFECT)>0 then
		Duel.ConfirmCards(1-tp,g)
		local ct=addPlayerAphro(1-tp,1)
		Era.Trigger(c,"arouse",nil,ct,c,tp)
	end
end

function s.sumfilter(c,tp)
	return c:IsFaceup() and c:IsControler(1-tp) and c:IsLocation(LOCATION_MZONE)
end
function s.sumcon(e,tp,eg,ep,ev,re,r,rp)
	return eg:IsExists(s.sumfilter,1,nil,tp)
end
function s.sumop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:IsFaceup() then return end
	local g=eg:Filter(s.sumfilter,nil,tp)
	for tc in aux.Next(g) do
		Era.Trigger(c,"summonArouse",tc,1,c,tp)
		Era.SetAroused(tc,c,nil,false,c)
		Era.AddAphrodisiacCounter(tc,c,1,c)
	end
end

function s.oppcount(tp)
	return Duel.GetMatchingGroupCount(function(tc) return tc:IsFaceup() and tc:GetCounter(COUNTER_APHRODISIAC)>0 end,tp,0,LOCATION_MZONE,nil)
end
function s.atkval(e,c)
	return s.oppcount(e:GetHandlerPlayer())*200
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
