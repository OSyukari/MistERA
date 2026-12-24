--79800 トリップアロマ・フォレスト (Trip Aroma Forest)
local s,id=GetID()
function s.initial_effect(c)
	--① Activate (HOPT): optionally add 1 Aroma monster from Deck to hand
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id,EFFECT_COUNT_CODE_OATH)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	--② End Phase (mandatory): +1 Aphrodisiac Counter & arouse all non-Aroma monsters on field, +1 player Aphrodisiac Counter on opp
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_COUNTER)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e2:SetCode(EVENT_PHASE+PHASE_END)
	e2:SetRange(LOCATION_FZONE)
	e2:SetCountLimit(1)
	e2:SetOperation(s.epop)
	c:RegisterEffect(e2)
	--③ Continuous: monsters with Aphrodisiac Counters become Attack Position, lose 800 ATK, and cannot be destroyed by battle
	local e3a=Effect.CreateEffect(c)
	e3a:SetType(EFFECT_TYPE_FIELD)
	e3a:SetCode(EFFECT_SET_POSITION)
	e3a:SetRange(LOCATION_FZONE)
	e3a:SetTargetRange(LOCATION_MZONE,LOCATION_MZONE)
	e3a:SetTarget(function(e,tc) return tc:IsFaceup() and tc:GetCounter(COUNTER_APHRODISIAC)>0 end)
	e3a:SetValue(POS_FACEUP_ATTACK)
	c:RegisterEffect(e3a)
	local e3b=Effect.CreateEffect(c)
	e3b:SetType(EFFECT_TYPE_FIELD)
	e3b:SetCode(EFFECT_UPDATE_ATTACK)
	e3b:SetRange(LOCATION_FZONE)
	e3b:SetTargetRange(LOCATION_MZONE,LOCATION_MZONE)
	e3b:SetTarget(function(e,tc) return tc:IsFaceup() and tc:GetCounter(COUNTER_APHRODISIAC)>0 end)
	e3b:SetValue(-800)
	c:RegisterEffect(e3b)
	local e3c=e3b:Clone()
	e3c:SetCode(EFFECT_INDESTRUCTIBLE_BATTLE)
	e3c:SetValue(1)
	c:RegisterEffect(e3c)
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
	return c:IsSetCard(SET_AROMA) and c:IsType(TYPE_MONSTER) and c:IsAbleToHand()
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

function s.epop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:IsFaceup() then return end
	local g=Duel.GetMatchingGroup(function(tc) return tc:IsFaceup() and not tc:IsSetCard(SET_AROMA) end,tp,LOCATION_MZONE,LOCATION_MZONE,nil)
	for tc in aux.Next(g) do
		Era.Trigger(c,"endPhase",tc,1,c,tp)
		Era.SetAroused(tc,c,nil,false,c)
		Era.AddAphrodisiacCounter(tc,c,1,c)
	end
	addPlayerAphro(1-tp,1)
end
