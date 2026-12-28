--39804 トリップアロマージ－ローリエ (Trip Aromage Laurel)
local s,id=GetID()
function s.initial_effect(c)
	--① Ignition (HOPT): Fusion Summon 1 Plant Fusion from Extra using hand/MZone/face-up SZone including self, then +1 player Aphrodisiac Counter on opponent
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_FUSION_SUMMON)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.fustg)
	e1:SetOperation(s.fusop)
	c:RegisterEffect(e1)
	--② GY Ignition (HOPT, Turn 2+): pay 800 LP; place self face-up in opp S/T Zone if no Laurel there
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id+100000)
	e2:SetCondition(s.plcon)
	e2:SetCost(s.plcost)
	e2:SetTarget(s.pltg)
	e2:SetOperation(s.plop)
	c:RegisterEffect(e2)
	--③a Mandatory trigger in S/T Zone: when controller activates a Spell, both players draw 1
	local e3a=Effect.CreateEffect(c)
	e3a:SetDescription(aux.Stringid(id,2))
	e3a:SetCategory(CATEGORY_DRAW)
	e3a:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e3a:SetCode(EVENT_CHAINING)
	e3a:SetRange(LOCATION_SZONE)
	e3a:SetCondition(s.drcon)
	e3a:SetOperation(s.drop)
	c:RegisterEffect(e3a)
	--③b Continuous in S/T Zone: if controller has 5 TripAroma cards in S/T Zone, controller cannot activate Spell Cards/effects
	local e3b=Effect.CreateEffect(c)
	e3b:SetType(EFFECT_TYPE_FIELD)
	e3b:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e3b:SetCode(EFFECT_CANNOT_ACTIVATE)
	e3b:SetRange(LOCATION_SZONE)
	e3b:SetTargetRange(1,0)
	e3b:SetCondition(s.lockcon)
	e3b:SetValue(function(e,re,tp) return re:IsActiveType(TYPE_SPELL) end)
	c:RegisterEffect(e3b)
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

function s.szfilter(c,e)
	return c:IsFaceup() and c:GetSequence()<5 and (not e or not c:IsImmuneToEffect(e))
end
function s.getfusmats(tp,e)
	local mg=Duel.GetFusionMaterial(tp)
	if e then mg=mg:Filter(aux.NOT(Card.IsImmuneToEffect),nil,e) end
	local sg=Duel.GetMatchingGroup(s.szfilter,tp,LOCATION_SZONE,0,nil,e)
	mg:Merge(sg)
	return mg
end
function s.fusfilter(c,e,tp,m,f,gc,chkf)
	return c:IsType(TYPE_FUSION) and c:IsRace(RACE_PLANT) and (not f or f(c))
		and c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_FUSION,tp,false,false)
		and c:CheckFusionMaterial(m,gc,chkf)
end
function s.fustg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then
		local chkf=tp
		local mg=s.getfusmats(tp,nil)
		return Duel.IsExistingMatchingCard(s.fusfilter,tp,LOCATION_EXTRA,0,1,nil,e,tp,mg,nil,c,chkf)
	end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA)
end
function s.fusop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or c:IsImmuneToEffect(e) then return end
	local chkf=tp
	local mg=s.getfusmats(tp,e)
	local sg=Duel.GetMatchingGroup(s.fusfilter,tp,LOCATION_EXTRA,0,nil,e,tp,mg,nil,c,chkf)
	if #sg>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local tc=sg:Select(tp,1,1,nil):GetFirst()
		local mat=Duel.SelectFusionMaterial(tp,tc,mg,c,chkf)
		tc:SetMaterial(mat)
		Duel.SendtoGrave(mat,REASON_EFFECT+REASON_MATERIAL+REASON_FUSION)
		Duel.BreakEffect()
		if Duel.SpecialSummon(tc,SUMMON_TYPE_FUSION,tp,tp,false,false,POS_FACEUP)>0 then
			tc:CompleteProcedure()
			local ct=addPlayerAphro(1-tp,1)
			Era.Trigger(c,"arouse",nil,ct,c,tp)
		end
	end
end

function s.plcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetTurnCount()>=2
		and not Duel.IsExistingMatchingCard(function(tc) return tc:IsFaceup() and tc:IsCode(id) end,tp,0,LOCATION_SZONE,1,nil)
end
function s.plcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.CheckLPCost(tp,800) end
	Duel.PayLPCost(tp,800)
end
function s.pltg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(1-tp,LOCATION_SZONE)>0 end
end
function s.plop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and Duel.GetLocationCount(1-tp,LOCATION_SZONE)>0 then
		Era.Trigger(c,"bloom",nil,1,c,tp)
		if Duel.MoveToField(c,tp,1-tp,LOCATION_SZONE,POS_FACEUP,true) then
			local e1=Effect.CreateEffect(c)
			e1:SetCode(EFFECT_CHANGE_TYPE)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
			e1:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
			c:RegisterEffect(e1)
		end
	end
end

function s.drcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsFaceup() and rp==tp and re:IsActiveType(TYPE_SPELL)
end
function s.drop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:IsFaceup() then return end
	Duel.Draw(tp,1,REASON_EFFECT)
	Duel.Draw(1-tp,1,REASON_EFFECT)
	Era.Trigger(c,"spellDraw",nil,1,c,tp)
end

function s.lockcon(e)
	local tp=e:GetHandlerPlayer()
	return e:GetHandler():IsFaceup()
		and Duel.GetMatchingGroupCount(function(tc) return tc:IsFaceup() and tc:GetSequence()<5 and tc:IsSetCard(SET_TRIP_AROMA) end,tp,LOCATION_SZONE,0,nil)>=5
end
