--59662 スタチューチュー・ゴルゴーン ケトー (Sucking Statue Gorgon Ceto)
local s,id=GetID()
local SET_SUCKING_STATUE=SET_SUCKING_STATUE or 0xe79
local COUNTER_MALIGNANT=COUNTER_MALIGNANT or 0x1e0b
local function getPlayerMalignant(p)
	return Duel.GetFlagEffect(p,COUNTER_MALIGNANT)>0 and Duel.GetFlagEffectLabel(p,COUNTER_MALIGNANT) or 0
end
local function addPlayerMalignant(p,delta)
	local cur=getPlayerMalignant(p)+(delta or 1)
	if cur<0 then cur=0 end
	if Duel.GetFlagEffect(p,COUNTER_MALIGNANT)==0 then
		Duel.RegisterFlagEffect(p,COUNTER_MALIGNANT,0,0,1,cur)
	else
		Duel.SetFlagEffectLabel(p,COUNTER_MALIGNANT,cur)
	end
	return cur
end
local function hasRuins(tp)
	return Duel.IsExistingMatchingCard(function(c) return c:IsFaceup() and c:IsCode(79595) end,tp,LOCATION_FZONE,0,1,nil)
end

function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddFusionProcFunRep(c,aux.FilterBoolFunction(Card.IsFusionSetCard,SET_SUCKING_STATUE),2,true)
	--① On Fusion Summon (HOPT): Set up to (# of differently-named Lv3 Sucking Statue monsters in GY) differently-named Sucking Statue Normal Traps from Deck
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetCountLimit(1,id)
	e1:SetCondition(function(e) return e:GetHandler():IsSummonType(SUMMON_TYPE_FUSION) end)
	e1:SetTarget(s.settg)
	e1:SetOperation(s.setop)
	c:RegisterEffect(e1)
	--② Trigger (HOPT): if Ruins on field and opp monster(s) leaves field, +1 player Malignant Counter on opp
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_LEAVE_FIELD)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,id+100000)
	e2:SetCondition(s.ctcon)
	e2:SetOperation(s.ctop)
	c:RegisterEffect(e2)
	--③ Opponent's End Phase (mandatory): if opp has 10+ player Malignant Counters, opp turns into Statue & you win
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,2))
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e3:SetCode(EVENT_PHASE+PHASE_END)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1)
	e3:SetCondition(s.wincon)
	e3:SetOperation(s.winop)
	c:RegisterEffect(e3)
end

function s.lv3filter(c)
	return c:IsSetCard(SET_SUCKING_STATUE) and c:IsType(TYPE_MONSTER) and c:IsLevel(3)
end
function s.trapfilter(c)
	return c:IsSetCard(SET_SUCKING_STATUE) and c:GetType()==TYPE_TRAP and c:IsSSetable()
end
function s.settg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
			and Duel.IsExistingMatchingCard(s.lv3filter,tp,LOCATION_GRAVE,0,1,nil)
			and Duel.IsExistingMatchingCard(s.trapfilter,tp,LOCATION_DECK,0,1,nil)
	end
end
function s.setop(e,tp,eg,ep,ev,re,r,rp)
	local ft=Duel.GetLocationCount(tp,LOCATION_SZONE)
	if ft<=0 then return end
	local ct=Duel.GetMatchingGroup(s.lv3filter,tp,LOCATION_GRAVE,0,nil):GetClassCount(Card.GetCode)
	local max=math.min(ft,ct)
	if max<=0 then return end
	local g=Duel.GetMatchingGroup(s.trapfilter,tp,LOCATION_DECK,0,nil)
	if #g==0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SET)
	local sg=g:SelectSubGroup(tp,aux.dncheck,false,1,math.min(max,g:GetClassCount(Card.GetCode)))
	if sg and #sg>0 then
		Duel.SSet(tp,sg)
	end
end

function s.lfFilter(c,tp)
	return c:IsPreviousLocation(LOCATION_MZONE) and c:IsPreviousControler(1-tp)
end
function s.ctcon(e,tp,eg,ep,ev,re,r,rp)
	return hasRuins(tp) and eg:IsExists(s.lfFilter,1,nil,tp)
end
function s.ctop(e,tp,eg,ep,ev,re,r,rp)
	if hasRuins(tp) then
		addPlayerMalignant(1-tp,1)
	end
end

function s.wincon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetTurnPlayer()==1-tp and getPlayerMalignant(1-tp)>=10
end
function s.winop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if getPlayerMalignant(1-tp)>=10 then
		Era.Trigger(c,"petrify_win",nil,getPlayerMalignant(1-tp),c,tp)
		Duel.Win(tp,0x46)
	end
end
